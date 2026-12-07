using System.Security.Cryptography;
using System.Text;
using AvaBot.Domain.Enums;

namespace AvaBot.Domain.Models;

/// <summary>
/// Link de recuperacao de senha (feature 025). O token vai so no email (no fragmento da URL); no
/// banco fica apenas o hash SHA-256, entao um vazamento do banco nao permite usar o link (FR-003).
/// </summary>
public class PasswordReset
{
    public const string Prefix = "avabot_pwd_";
    private const int RandomBytes = 32;
    // Prefixo (11) + 32 bytes em base64url sem padding (43).
    public const int ExpectedLength = 54;
    public const int ValidityHours = 1;
    public const int MaxRequestsPerHour = 3;

    public long PasswordResetId { get; set; }
    public long UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public PasswordResetStatus Status { get; set; } = PasswordResetStatus.Pending;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public User? User { get; set; }

    public bool IsUsableAt(DateTime now) => Status == PasswordResetStatus.Pending && ExpiresAt > now;

    public static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(RandomBytes);
        var base64Url = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return Prefix + base64Url;
    }

    /// <summary>SHA-256 simples (o token ja tem 256 bits aleatorios); deterministico para servir de indice.</summary>
    public static string ComputeHash(string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token ?? string.Empty));
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>Evita consultar o banco com qualquer valor que nao tenha o formato de um token.</summary>
    public static bool HasExpectedFormat(string? token)
    {
        return !string.IsNullOrEmpty(token)
            && token.Length == ExpectedLength
            && token.StartsWith(Prefix, StringComparison.Ordinal);
    }
}
