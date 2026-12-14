namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>E-mail ao dono controlado por dia (feature 040).</summary>
public enum DailyNotice
{
    LowBalance,
    Exhausted,
    DailyCap
}

/// <summary>Feature 040: consumo publico do dia por agente (teto diario) e e-mails unicos por dia ao dono.</summary>
public interface IAgentDailyUsageRepository
{
    /// <summary>Soma tokens ao consumo publico do dia, de forma atomica (cria a linha se preciso).</summary>
    Task AddPublicTokensAsync(long agentId, DateOnly day, long tokens);

    /// <summary>Tokens publicos consumidos no dia (0 se nao houver linha).</summary>
    Task<long> GetPublicTokensAsync(long agentId, DateOnly day);

    /// <summary>
    /// Marca o e-mail como enviado no dia; devolve true so para quem marcou primeiro (evita e-mail duplicado com
    /// perguntas simultaneas).
    /// </summary>
    Task<bool> TryMarkNotifiedAsync(long agentId, DateOnly day, DailyNotice notice);
}
