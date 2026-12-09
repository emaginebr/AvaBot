using System.Security.Cryptography;
using System.Text;

namespace AvaBot.Domain.Models;

/// <summary>
/// Codigo de confirmacao do e-mail (feature 036, research R2). Um registro por envio. O codigo de 6 digitos
/// vai so no e-mail; no banco fica apenas o SHA-256 de "{userId}:{code}".
/// </summary>
public class EmailVerificationCode
{
    public const int CodeLength = 6;
    public const int ValidityMinutes = 15;
    public const int MaxAttempts = 5;
    public const int ResendCooldownSeconds = 60;
    public const int MaxSendsPerHour = 5;

    public long EmailVerificationCodeId { get; set; }
    public long UserId { get; set; }
    /// <summary>E-mail para o qual o codigo foi enviado. A confirmacao so vale se ainda for o e-mail da conta.</summary>
    public string Email { get; set; } = string.Empty;
    public string CodeHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? InvalidatedAt { get; set; }

    public User? User { get; set; }

    /// <summary>Vigente: nao usado, nao invalidado e dentro da validade.</summary>
    public bool IsCurrentAt(DateTime now) => UsedAt == null && InvalidatedAt == null && ExpiresAt > now;

    public int AttemptsLeft => Math.Max(0, MaxAttempts - Attempts);

    /// <summary>6 digitos com zeros a esquerda, de um gerador criptografico.</summary>
    public static string GenerateCode()
    {
        return RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    }

    /// <summary>SHA-256 hex de "{userId}:{code}": o mesmo codigo gera hashes diferentes em contas diferentes.</summary>
    public static string ComputeHash(long userId, string code)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{code}"));
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>Compara o codigo informado com o hash gravado em tempo constante.</summary>
    public bool Matches(string code)
    {
        var expected = Encoding.ASCII.GetBytes(CodeHash ?? string.Empty);
        var actual = Encoding.ASCII.GetBytes(ComputeHash(UserId, code ?? string.Empty));
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public static bool HasExpectedFormat(string? code)
    {
        return code != null && code.Length == CodeLength && code.All(char.IsAsciiDigit);
    }
}
