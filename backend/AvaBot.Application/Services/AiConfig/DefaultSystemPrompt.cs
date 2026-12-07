namespace AvaBot.Application.Services.AiConfig;

/// <summary>Prompt de sistema padrao dos agentes novos (feature 027, research R7): recurso embutido.</summary>
public static class DefaultSystemPrompt
{
    public const string ResourceName = "Prompts/DefaultSystemPrompt.md";

    private static readonly Lazy<string> Embedded = new(() =>
    {
        using var stream = typeof(DefaultSystemPrompt).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Recurso {ResourceName} nao encontrado.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    });

    /// <summary>O prompt configurado em AvaBotModels:DefaultSystemPrompt, ou o embutido.</summary>
    public static string Resolve(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? Embedded.Value : configured.Trim();
}
