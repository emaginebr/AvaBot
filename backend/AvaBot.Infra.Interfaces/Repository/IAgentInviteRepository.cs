namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Convites para virar membro de um agente (feature 023).</summary>
public interface IAgentInviteRepository<T> where T : class
{
    /// <summary>Convite pelo hash do token, com agente e quem convidou carregados.</summary>
    Task<T?> GetByTokenHashAsync(string tokenHash);
    /// <summary>Convite com status pendente (vencido ou nao) para o agente e email.</summary>
    Task<T?> GetPendingAsync(long agentId, string email);
    /// <summary>Convites pendentes e no prazo do agente, com quem convidou carregado.</summary>
    Task<List<T>> ListPendingByAgentAsync(long agentId, DateTime now);
    Task<T?> GetByIdAsync(long agentId, long inviteId);
    Task<T> AddAsync(T invite);
    Task<T> UpdateAsync(T invite);
}
