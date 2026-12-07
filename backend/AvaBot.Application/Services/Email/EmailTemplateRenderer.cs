using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace AvaBot.Application.Services.Email;

/// <summary>Assunto, HTML e texto prontos para envio.</summary>
public record RenderedEmail(string Subject, string Html, string Text);

/// <summary>Modelo ausente, campo sem valor ou sintaxe invalida. Nunca traz os valores dos campos.</summary>
public class EmailTemplateException : Exception
{
    public EmailTemplateException(string message) : base(message) { }
}

/// <summary>
/// Monta os emails a partir de EmailTemplates/ (recurso embutido). Sintaxe: {{campo}} (codificado
/// com HtmlEncode no HTML, cru no texto e no assunto) e {{{content}}}, so na moldura. Contrato em
/// specs/025-transactional-emails/contracts/email-templates.md.
/// </summary>
public class EmailTemplateRenderer
{
    public const string AppName = "AvaBot";
    private const string ResourcePrefix = "EmailTemplates/";
    private const string RawContentField = "content";

    // {{{campo}}} (cru) ou {{campo}} (codificado no HTML). Nome: letras e numeros.
    private static readonly Regex Placeholder = new(@"\{\{\{([A-Za-z0-9]+)\}\}\}|\{\{([A-Za-z0-9]+)\}\}", RegexOptions.Compiled);

    private static readonly Assembly ResourceAssembly = typeof(EmailTemplateRenderer).Assembly;
    private static readonly IReadOnlyDictionary<string, string> ResourceNames = ResourceAssembly
        .GetManifestResourceNames()
        .Where(n => n.Replace('\\', '/').StartsWith(ResourcePrefix, StringComparison.Ordinal))
        .ToDictionary(n => n.Replace('\\', '/'), n => n, StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);
    private readonly string _subjectPrefix;
    private readonly string _appUrl;

    public EmailTemplateRenderer(IConfiguration configuration, EmailLinkBuilder links)
    {
        _subjectPrefix = configuration["Email:SubjectPrefix"] ?? string.Empty;
        _appUrl = links.BaseUrl;
    }

    public RenderedEmail Render(EmailTemplate template, IReadOnlyDictionary<string, string> fields)
    {
        var values = new Dictionary<string, string>(fields, StringComparer.Ordinal)
        {
            ["appName"] = AppName,
            ["appUrl"] = _appUrl,
            ["year"] = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture)
        };

        var folder = template.Folder();
        var subjectBody = Fill(Load($"{folder}/subject.txt"), values, encode: false, file: $"{folder}/subject.txt");
        var subject = SingleLine(_subjectPrefix + subjectBody);

        var htmlBody = Fill(Load($"{folder}/body.html"), values, encode: true, file: $"{folder}/body.html");
        var textBody = Fill(Load($"{folder}/body.txt"), values, encode: false, file: $"{folder}/body.txt");

        var layoutValues = new Dictionary<string, string>(values, StringComparer.Ordinal) { ["title"] = subject };
        var html = Fill(Load("_layout.html"), layoutValues, encode: true, file: "_layout.html", rawContent: htmlBody);
        var text = Fill(Load("_layout.txt"), layoutValues, encode: false, file: "_layout.txt", rawContent: textBody);

        return new RenderedEmail(subject, html, text);
    }

    /// <summary>Pastas de modelo encontradas no assembly (para o teste de contrato).</summary>
    public static IReadOnlyCollection<string> AvailableFolders() => ResourceNames.Keys
        .Select(k => k[ResourcePrefix.Length..])
        .Where(k => k.Contains('/'))
        .Select(k => k[..k.IndexOf('/')])
        .Distinct(StringComparer.Ordinal)
        .ToList();

    private string Load(string relativePath)
    {
        return _cache.GetOrAdd(relativePath, path =>
        {
            if (!ResourceNames.TryGetValue(ResourcePrefix + path, out var resourceName))
                throw new EmailTemplateException($"Modelo de email não encontrado: {path}");

            using var stream = ResourceAssembly.GetManifestResourceStream(resourceName)
                ?? throw new EmailTemplateException($"Modelo de email não encontrado: {path}");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        });
    }

    private static string Fill(string source, IReadOnlyDictionary<string, string> values, bool encode, string file,
        string? rawContent = null)
    {
        // Sobra de {{ ou }} no proprio modelo (fora dos campos validos) e erro de sintaxe.
        var withoutPlaceholders = Placeholder.Replace(source, string.Empty);
        if (withoutPlaceholders.Contains("{{", StringComparison.Ordinal) || withoutPlaceholders.Contains("}}", StringComparison.Ordinal))
            throw new EmailTemplateException($"Campo mal formado em {file}");

        return Placeholder.Replace(source, match =>
        {
            if (match.Groups[1].Success)
            {
                var rawName = match.Groups[1].Value;
                if (rawName != RawContentField || rawContent == null)
                    throw new EmailTemplateException($"{{{{{{{rawName}}}}}}} só pode ser usado na moldura, em {file}");
                return rawContent;
            }

            var name = match.Groups[2].Value;
            if (!values.TryGetValue(name, out var value) || value == null)
                throw new EmailTemplateException($"Campo '{name}' sem valor em {file}");
            return encode ? WebUtility.HtmlEncode(value) : value;
        });
    }

    // Sem quebra de linha no assunto: evita injecao de cabecalho.
    private static string SingleLine(string value) =>
        value.Replace("\r", " ").Replace("\n", " ").Trim();
}
