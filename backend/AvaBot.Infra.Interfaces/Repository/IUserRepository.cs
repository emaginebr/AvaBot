namespace AvaBot.Infra.Interfaces.Repository;

public interface IUserRepository<T> where T : class
{
    Task<T?> GetByIdAsync(long id);
    /// <summary>Busca pelo e-mail ja normalizado (User.NormalizeEmail).</summary>
    Task<T?> GetByEmailAsync(string normalizedEmail);
    Task<bool> EmailExistsAsync(string normalizedEmail);
    Task<int> CountAsync();
    Task<T> CreateAsync(T user);
    Task<T> UpdateAsync(T user);
    /// <summary>Feature 032: grava o CPF/CNPJ (so digitos) e o cliente do Asaas do usuario.</summary>
    Task UpdateBillingAsync(long userId, string? cpfCnpj, string? asaasCustomerId);
}
