namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Imagem do agente (feature 028, research R6): uma linha por agente.</summary>
public interface IAgentImageRepository<T> where T : class
{
    Task<T?> GetAsync(long agentId);

    /// <summary>So o sha256 (sem os bytes), para montar o imageUrl.</summary>
    Task<string?> GetHashAsync(long agentId);

    /// <summary>sha256 por agente, numa consulta so (listas de agentes).</summary>
    Task<Dictionary<long, string>> GetHashesAsync(IEnumerable<long> agentIds);

    /// <summary>Cria ou substitui a imagem do agente.</summary>
    Task<T> UpsertAsync(T image);

    /// <summary>Remove a imagem; devolve false se nao havia.</summary>
    Task<bool> DeleteAsync(long agentId);
}
