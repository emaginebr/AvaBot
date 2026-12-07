namespace AvaBot.DTO;

/// <summary>De onde vem o modelo do agente (feature 027). Valores novos entram no fim.</summary>
public enum AiMode
{
    /// <summary>Modelos fornecidos pela AvaBot (configuracao do sistema), sujeitos a cota mensal.</summary>
    AvaBot = 1,
    /// <summary>Modelo e chave do proprio usuario; sem cota.</summary>
    Own = 2
}

/// <summary>Provedor de IA (feature 027). Valores novos entram no fim.</summary>
public enum AiProvider
{
    OpenAI = 1,
    Qwen = 2,
    Claude = 3
}

/// <summary>Protocolo da URL do provedor (feature 027): define o formato das chamadas.</summary>
public enum AiApiFormat
{
    OpenAICompatible = 1,
    AnthropicCompatible = 2
}

public static class AiProviderNames
{
    public static string ToKey(this AiProvider provider) => provider switch
    {
        AiProvider.OpenAI => "openai",
        AiProvider.Qwen => "qwen",
        AiProvider.Claude => "claude",
        _ => provider.ToString().ToLowerInvariant()
    };

    public static AiProvider? ParseProvider(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "openai" => AiProvider.OpenAI,
        "qwen" => AiProvider.Qwen,
        "claude" => AiProvider.Claude,
        _ => null
    };

    public static string ToKey(this AiApiFormat format) =>
        format == AiApiFormat.AnthropicCompatible ? "anthropic" : "openai";

    public static AiApiFormat? ParseFormat(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "openai" => AiApiFormat.OpenAICompatible,
        "anthropic" => AiApiFormat.AnthropicCompatible,
        _ => null
    };

    public static string ToKey(this AiMode mode) => mode == AiMode.Own ? "own" : "avabot";

    public static AiMode? ParseMode(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "avabot" => AiMode.AvaBot,
        "own" => AiMode.Own,
        _ => null
    };

    public static string Label(this AiProvider provider) => provider switch
    {
        AiProvider.OpenAI => "OpenAI (ChatGPT)",
        AiProvider.Qwen => "Qwen",
        AiProvider.Claude => "Claude",
        _ => provider.ToString()
    };
}
