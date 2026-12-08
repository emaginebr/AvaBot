using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>Transacao do AvaBotContext do escopo, compartilhada por todos os repositorios da requisicao.</summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly AvaBotContext _context;

    public UnitOfWork(AvaBotContext context)
    {
        _context = context;
    }

    public async Task ExecuteInTransactionAsync(Func<Task> work)
    {
        if (_context.Database.CurrentTransaction != null)
        {
            await work();
            return;
        }

        // Sem CommitAsync (excecao), o Dispose desfaz a transacao.
        await using var transaction = await _context.Database.BeginTransactionAsync();
        await work();
        await transaction.CommitAsync();
    }
}
