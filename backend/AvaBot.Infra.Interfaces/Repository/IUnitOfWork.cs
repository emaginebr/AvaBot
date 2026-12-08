namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>
/// Transacao que envolve varios repositorios do mesmo escopo (feature 031, research R6): a troca de plano e a
/// compra de tokens gravam o agente, o saldo e a compra juntos, ou nada.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Executa <paramref name="work"/> numa transacao e confirma no fim; qualquer excecao desfaz tudo. Dentro de
    /// uma transacao ja aberta, so executa (a transacao de fora decide).
    /// </summary>
    Task ExecuteInTransactionAsync(Func<Task> work);
}
