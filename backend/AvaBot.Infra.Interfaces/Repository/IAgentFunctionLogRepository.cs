namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Registro de uso das funcoes do agente (feature 029, FR-015).</summary>
public interface IAgentFunctionLogRepository<T> where T : class
{
    Task InsertAsync(T log);

    /// <summary>Pagina dos registros do agente desde a data, mais recentes primeiro, com token e usuario carregados.</summary>
    Task<(List<T> Items, int Total)> ListPageAsync(long agentId, int page, int pageSize, DateTime since);

    /// <summary>Apaga os registros anteriores a data; devolve quantos foram apagados.</summary>
    Task<int> DeleteOlderThanAsync(DateTime cutoff);
}
