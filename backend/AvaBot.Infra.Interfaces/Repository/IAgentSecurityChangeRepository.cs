namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Feature 041: registro das alteracoes de seguranca do agente.</summary>
public interface IAgentSecurityChangeRepository<T> where T : class
{
    Task AddRangeAsync(IReadOnlyCollection<T> changes);
}
