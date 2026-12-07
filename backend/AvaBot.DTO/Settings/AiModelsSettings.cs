namespace AvaBot.DTO.Settings;

/// <summary>
/// Catalogo dos provedores de IA (feature 027, research R6): URLs padrao e modelos oferecidos na tela
/// "Modelos de IA". Fica na configuracao comum do ambiente; nenhuma chave aqui.
/// </summary>
public class AiModelsSettings
{
    public const string SectionName = "AiModels";

    public AiProviderCatalog OpenAI { get; set; } = new()
    {
        BaseUrl = "https://api.openai.com/v1"
    };

    public AiProviderCatalog Qwen { get; set; } = new()
    {
        OpenAICompatibleUrl = "https://dashscope-intl.aliyuncs.com/compatible-mode/v1",
        AnthropicCompatibleUrl = "https://dashscope-intl.aliyuncs.com/apps/anthropic"
    };

    public AiProviderCatalog Claude { get; set; } = new()
    {
        BaseUrl = "https://api.anthropic.com"
    };

    public AiProviderCatalog For(AiProvider provider) => provider switch
    {
        AiProvider.OpenAI => OpenAI,
        AiProvider.Qwen => Qwen,
        AiProvider.Claude => Claude,
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };

    /// <summary>Formato que o provedor usa; so o Qwen deixa escolher.</summary>
    public static AiApiFormat FormatFor(AiProvider provider, AiApiFormat? chosen) => provider switch
    {
        AiProvider.OpenAI => AiApiFormat.OpenAICompatible,
        AiProvider.Claude => AiApiFormat.AnthropicCompatible,
        _ => chosen ?? AiApiFormat.OpenAICompatible
    };

    /// <summary>URL padrao do provedor no formato dado.</summary>
    public string DefaultUrl(AiProvider provider, AiApiFormat format)
    {
        var catalog = For(provider);
        if (provider != AiProvider.Qwen)
            return catalog.BaseUrl;
        return format == AiApiFormat.AnthropicCompatible ? catalog.AnthropicCompatibleUrl : catalog.OpenAICompatibleUrl;
    }
}

public class AiProviderCatalog
{
    /// <summary>URL do provedor (OpenAI, Claude).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Qwen: URL compativel com OpenAI.</summary>
    public string OpenAICompatibleUrl { get; set; } = string.Empty;

    /// <summary>Qwen: URL compativel com Claude (Anthropic).</summary>
    public string AnthropicCompatibleUrl { get; set; } = string.Empty;

    public List<string> Models { get; set; } = new();
}
