namespace AvaBot.DTO.Settings;

/// <summary>
/// Modelos fornecidos pela AvaBot (feature 027, research R6). So a <see cref="ApiKey"/> e secret
/// (variavel AvaBotModels__ApiKey); o resto fica no appsettings do ambiente. Sem chave, a API sobe e os
/// agentes no modo AvaBot respondem "Sistema nao disponivel".
/// </summary>
public class AvaBotModelsSettings
{
    public const string SectionName = "AvaBotModels";
    public const long DEFAULT_MONTHLY_TOKEN_QUOTA = 1_000_000;

    public AiProvider Provider { get; set; } = AiProvider.Qwen;
    public string Model { get; set; } = "qwen3.7-plus";
    /// <summary>So para o Qwen; OpenAI e Claude tem formato fixo.</summary>
    public AiApiFormat ApiFormat { get; set; } = AiApiFormat.OpenAICompatible;
    /// <summary>Nula ou vazia: URL padrao do catalogo.</summary>
    public string? BaseUrl { get; set; }
    public string ApiKey { get; set; } = string.Empty;
    /// <summary>
    /// Raciocinio (thinking) dos modelos Qwen. Desligado por padrao: ligado, cada resposta gasta
    /// centenas de tokens de raciocinio, que saem da cota mensal do agente.
    /// </summary>
    public bool EnableThinking { get; set; }
    public long MonthlyTokenQuota { get; set; } = DEFAULT_MONTHLY_TOKEN_QUOTA;
    /// <summary>Sobrescreve o prompt padrao embutido (Prompts/DefaultSystemPrompt.md).</summary>
    public string? DefaultSystemPrompt { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model);
}
