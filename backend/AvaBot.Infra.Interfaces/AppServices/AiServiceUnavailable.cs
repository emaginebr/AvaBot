namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>Texto unico de "sistema nao disponivel" de todos os canais (feature 027, research R10).</summary>
public static class AiServiceUnavailable
{
    public const string Message = "Sistema não disponível no momento. Tente novamente mais tarde.";
    public const string QuotaErrorCode = "token_quota_exhausted";
    public const string NotConfiguredErrorCode = "avabot_models_not_configured";

    /// <summary>A excecao significa que a IA esta indisponivel para o agente (sem saldo ou sem configuracao).</summary>
    public static bool Is(Exception ex) => ex is TokenQuotaExceededException or AvaBotModelsNotConfiguredException;

    public static string ErrorCode(Exception ex) =>
        ex is TokenQuotaExceededException ? QuotaErrorCode : NotConfiguredErrorCode;
}

/// <summary>O agente esgotou a cota mensal de tokens dos modelos da AvaBot (feature 027, FR-017).</summary>
public class TokenQuotaExceededException : InvalidOperationException
{
    public long AgentId { get; }

    public TokenQuotaExceededException(long agentId)
        : base($"Agente {agentId} sem saldo de tokens no mes.")
    {
        AgentId = agentId;
    }
}

/// <summary>Os modelos da AvaBot nao tem chave configurada no ambiente (AvaBotModels__ApiKey).</summary>
public class AvaBotModelsNotConfiguredException : InvalidOperationException
{
    public AvaBotModelsNotConfiguredException()
        : base("Modelos da AvaBot sem chave configurada (AvaBotModels:ApiKey).") { }
}
