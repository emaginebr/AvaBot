namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Imagem do agente (feature 028, research R6): uma linha por agente.</summary>
public interface IAgentImageRepository<T> where T : class
{
    Task<T?> GetAsync(long agentId);

    /// <summary>So o sha256 (sem os bytes), para montar o imageUrl.</summary>
    Task<string?> GetHashAsync(long agentId);

    /// <summary>sha256 por agente, numa consulta so (listas de agentes).</summary>
    Task<Dictionary<long, string>> GetHashesAsync(IEnumerable<long> agentIds);

    /// <summary>
    /// Cria ou substitui a imagem propria do agente e, na mesma transacao, limpa a imagem pronta
    /// (avabot_agents.image_preset, feature 030).
    /// </summary>
    Task<T> UpsertAsync(T image);

    /// <summary>
    /// Remove a imagem propria e limpa a imagem pronta (feature 030), numa transacao; devolve false se
    /// nao havia nenhuma das duas.
    /// </summary>
    Task<bool> DeleteAsync(long agentId);

    /// <summary>
    /// Feature 030: apaga a imagem propria e grava a chave da imagem pronta em avabot_agents.image_preset,
    /// numa transacao (as duas nunca coexistem).
    /// </summary>
    Task SelectPresetAsync(long agentId, string preset);
}
