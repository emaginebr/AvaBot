namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Cartao salvo da conta (feature 034): no maximo um por usuario.</summary>
public interface IUserSavedCardRepository<T> where T : class
{
    /// <summary>Cartao salvo do usuario; nulo sem cartao.</summary>
    Task<T?> GetByUserAsync(long userId);
    /// <summary>Grava ou substitui o cartao do usuario (indice unico em user_id).</summary>
    Task<T> UpsertAsync(T card);
    /// <summary>Apaga o cartao do usuario. Devolve false quando nao havia cartao.</summary>
    Task<bool> DeleteByUserAsync(long userId);
    /// <summary>
    /// Apaga o cartao do usuario so se updated_at &lt;= <paramref name="notUpdatedAfter"/> (DELETE condicional, research
    /// R10). Devolve false quando nao havia cartao ou ele foi substituido depois.
    /// </summary>
    Task<bool> DeleteByUserIfNotUpdatedAfterAsync(long userId, DateTime notUpdatedAfter);
}
