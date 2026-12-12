using System.Reflection;
using System.Security.Cryptography;

namespace AvaBot.Application.Services.Plans;

/// <summary>Linha do catalogo: chave estavel, nome exibido, recurso embutido, se esta na galeria e a ordem.</summary>
public sealed record AgentImagePresetDefinition(string Key, string Name, string ResourceName, bool Active, int Order);

/// <summary>Imagem pronta carregada: bytes, tipo detectado pelos bytes e SHA-256 (hex minusculo, e o ETag).</summary>
public sealed record AgentImagePreset(string Key, string Name, string ContentType, byte[] Content, string Sha256, bool Active, int Order);

/// <summary>
/// Catalogo das imagens prontas do agente (feature 030, research R2). Singleton: os bytes sao lidos do
/// recurso embutido e o SHA-256 e calculado uma vez, na subida; recurso ausente ou que nao seja imagem
/// impede a API de subir (InvalidOperationException).
/// <para>
/// <b>Acrescentar uma personagem</b>: salvar o retrato quadrado em PNG (a mesma foto do chat em frontend/public) em
/// <c>backend/AvaBot.Application/AgentImagePresets/&lt;chave&gt;.png</c> (o csproj ja embute todo *.png da
/// pasta como <c>AgentImagePresets/&lt;arquivo&gt;</c>) e acrescentar uma linha em <see cref="Definitions"/>
/// com a chave (minusculas, sem espacos, ate 40 caracteres, nunca reaproveitada), o nome exibido,
/// <c>Active = true</c> e a ordem na galeria.
/// </para>
/// <para>
/// <b>Retirar uma personagem</b>: marcar <c>Active = false</c>. Ela sai da galeria, mas continua servida
/// aos agentes que ja a escolheram. <b>Nunca</b> apagar a linha nem o arquivo: a chave fica gravada em
/// <c>avabot_agents.image_preset</c> e esses agentes voltariam para a imagem padrao.
/// </para>
/// </summary>
public sealed class AgentImagePresetCatalog
{
    public const int KeyMaxLength = 40;
    public const string ResourcePrefix = "AgentImagePresets/";

    /// <summary>Lista fixa das imagens prontas (ordem da galeria em Order).</summary>
    public static readonly IReadOnlyList<AgentImagePresetDefinition> Definitions =
    [
        new("ava", "Ava", ResourcePrefix + "ava.png", Active: true, Order: 1),
        new("bia", "Bia", ResourcePrefix + "bia.png", Active: true, Order: 2),
        new("lia", "Lia", ResourcePrefix + "lia.png", Active: true, Order: 3),
        new("zoe", "Zoe", ResourcePrefix + "zoe.png", Active: true, Order: 4),
        new("leo", "Leo", ResourcePrefix + "leo.png", Active: true, Order: 5),
        new("kai", "Kai", ResourcePrefix + "kai.png", Active: true, Order: 6),
        new("davi", "Davi", ResourcePrefix + "davi.png", Active: true, Order: 7),
        new("gui", "Gui", ResourcePrefix + "gui.png", Active: true, Order: 8)
    ];

    private static readonly Lazy<AgentImagePresetCatalog> DefaultInstance =
        new(() => new AgentImagePresetCatalog(Definitions, typeof(AgentImagePresetCatalog).Assembly));

    /// <summary>Catalogo real (lista fixa e recursos deste assembly).</summary>
    public static AgentImagePresetCatalog Default => DefaultInstance.Value;

    private readonly Dictionary<string, AgentImagePreset> _byKey;
    private readonly IReadOnlyList<AgentImagePreset> _active;

    /// <summary>Monta o catalogo a partir de uma lista e de um assembly com os recursos (usado pelos testes).</summary>
    public AgentImagePresetCatalog(IEnumerable<AgentImagePresetDefinition> definitions, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(assembly);

        _byKey = new Dictionary<string, AgentImagePreset>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            var preset = Load(definition, assembly);
            if (!_byKey.TryAdd(preset.Key, preset))
                throw new InvalidOperationException($"Imagem pronta repetida no catalogo: '{preset.Key}'.");
        }

        _active = _byKey.Values
            .Where(p => p.Active)
            .OrderBy(p => p.Order)
            .ThenBy(p => p.Key, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Todas as imagens prontas, inclusive as retiradas.</summary>
    public IReadOnlyCollection<AgentImagePreset> All => _byKey.Values;

    /// <summary>Imagem pronta pela chave, sem diferenciar maiusculas; inclui as inativas. Nula se nao existe.</summary>
    public AgentImagePreset? Find(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : _byKey.GetValueOrDefault(key.Trim());

    /// <summary>Imagens da galeria (ativas), na ordem.</summary>
    public IReadOnlyList<AgentImagePreset> ListActive() => _active;

    /// <summary>URL da previa: /agent-image-presets/{key}/image?v={sha256[..8]}.</summary>
    public static string BuildPreviewUrl(AgentImagePreset preset) =>
        $"/agent-image-presets/{Uri.EscapeDataString(preset.Key)}/image?v={preset.Sha256[..Math.Min(AgentImageService.VersionLength, preset.Sha256.Length)]}";

    private static AgentImagePreset Load(AgentImagePresetDefinition definition, Assembly assembly)
    {
        var key = definition.Key ?? string.Empty;
        if (key.Length == 0 || key.Length > KeyMaxLength || key != key.ToLowerInvariant() || key.Any(char.IsWhiteSpace))
            throw new InvalidOperationException($"Chave de imagem pronta invalida: '{key}'.");
        if (string.IsNullOrWhiteSpace(definition.Name))
            throw new InvalidOperationException($"Imagem pronta '{key}' sem nome.");

        using var stream = assembly.GetManifestResourceStream(definition.ResourceName)
            ?? throw new InvalidOperationException($"Imagem pronta '{key}' nao encontrada no recurso '{definition.ResourceName}'.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var content = buffer.ToArray();

        var contentType = AgentImageService.DetectContentType(content)
            ?? throw new InvalidOperationException($"O recurso '{definition.ResourceName}' nao e uma imagem PNG, JPEG ou WebP.");
        var sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

        return new AgentImagePreset(key, definition.Name, contentType, content, sha256, definition.Active, definition.Order);
    }
}
