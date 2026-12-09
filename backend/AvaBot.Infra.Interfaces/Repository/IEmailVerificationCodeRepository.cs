namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Codigos de confirmacao do e-mail (feature 036). So o hash do codigo e gravado.</summary>
public interface IEmailVerificationCodeRepository<T> where T : class
{
    Task<T> CreateAsync(T code);
    /// <summary>Codigo vigente: o ultimo do usuario sem used_at e invalidated_at e com expires_at depois de now.</summary>
    Task<T?> GetCurrentAsync(long userId, DateTime now);
    /// <summary>Ultimo codigo enviado ao usuario, em qualquer estado (limite de 60 s entre envios).</summary>
    Task<T?> GetLastAsync(long userId);
    /// <summary>Codigos enviados ao usuario desde o instante dado (limite de 5 por hora).</summary>
    Task<int> CountSinceAsync(long userId, DateTime since);
    /// <summary>Data do envio mais antigo desde o instante dado (para dizer quando o limite por hora libera).</summary>
    Task<DateTime?> GetFirstCreatedSinceAsync(long userId, DateTime since);
    /// <summary>Invalida os codigos ainda abertos (sem used_at e invalidated_at) do usuario.</summary>
    Task InvalidateOpenAsync(long userId, DateTime now);
    Task<T> UpdateAsync(T code);
}
