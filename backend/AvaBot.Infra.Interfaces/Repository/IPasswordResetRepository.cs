namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Links de recuperacao de senha (feature 025).</summary>
public interface IPasswordResetRepository<T> where T : class
{
    Task<T> AddAsync(T reset);
    /// <summary>Link pelo hash do token, com o usuario carregado.</summary>
    Task<T?> GetByTokenHashAsync(string tokenHash);
    /// <summary>Links criados para a conta desde o instante dado (limite de 3 por hora).</summary>
    Task<int> CountCreatedSinceAsync(long userId, DateTime since);
    /// <summary>Marca como cancelados os links pendentes da conta.</summary>
    Task CancelPendingAsync(long userId, DateTime now);
    Task<T> UpdateAsync(T reset);
}
