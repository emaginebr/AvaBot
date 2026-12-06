using System.Security.Cryptography;
using System.Text;
using AvaBot.Domain.Enums;

namespace AvaBot.Domain.Models;

/// <summary>
/// Convite para um usuario virar membro de um agente (feature 023). O link leva o token; no banco
/// ficam o hash (para localizar) e uma copia cifrada (para o membro copiar o link de novo).
/// </summary>
public class AgentInvite
{
    public const string Prefix = "avabot_inv_";
    private const int RandomBytes = 32;
    // Prefixo (11) + 32 bytes em base64url sem padding (43).
    public const int ExpectedLength = 54;
    public const int ValidityDays = 7;

    public long AgentInviteId { get; set; }
    public long AgentId { get; set; }
    public string Email { get; set; } = string.Empty;
    public long InvitedByUserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string? TokenEncrypted { get; set; }
    public AgentInviteStatus Status { get; set; } = AgentInviteStatus.Pending;
    public DateTime ExpiresAt { get; set; }
    public long? AcceptedByUserId { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Agent? Agent { get; set; }
    public User? InvitedBy { get; set; }
    public User? AcceptedBy { get; set; }

    public bool IsPendingAt(DateTime now) => Status == AgentInviteStatus.Pending && ExpiresAt > now;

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
