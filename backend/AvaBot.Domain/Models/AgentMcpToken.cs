using System.Security.Cryptography;
using System.Text;

namespace AvaBot.Domain.Models;

/// <summary>
/// Token de acesso MCP de um agente (feature 029): conecta um assistente de IA ao servidor MCP para
/// operar so este agente. O valor em claro so existe na criacao; aqui fica apenas o hash SHA-256.
/// </summary>
public class AgentMcpToken
{
    public const string Prefix = "avabot_agt_";
    /// <summary>Prefixo das chaves MCP por conta (feature 017), que deixaram de valer (FR-012).</summary>
    public const string LegacyPrefix = "avabot_mcp_";
    private const int RandomBytes = 32;
    // Prefixo (11) + 32 bytes em base64url sem padding (43).
    public const int ExpectedLength = 54;
    public const int TokenPrefixLength = 8;

    public const int StatusRevoked = 0;
    public const int StatusActive = 1;

    public long AgentMcpTokenId { get; set; }
    public long AgentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public string TokenPrefix { get; set; } = string.Empty;
    /// <summary>Quem criou; o token continua valendo se a pessoa sair do agente (FR-007).</summary>
    public long? CreatedByUserId { get; set; }
    public int Status { get; set; } = StatusActive;
    public DateTime CreatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public Agent? Agent { get; set; }
    public User? CreatedBy { get; set; }

    public bool IsActive => Status == StatusActive;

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

    /// <summary>Evita consultar o banco para um JWT do painel ou qualquer outro valor que nao seja um token.</summary>
    public static bool HasExpectedFormat(string? token)
    {
        return !string.IsNullOrEmpty(token)
            && token.Length == ExpectedLength
            && token.StartsWith(Prefix, StringComparison.Ordinal);
    }

    /// <summary>Valor com o prefixo das chaves por conta (avabot_mcp_), que nao valem mais.</summary>
    public static bool IsLegacyKey(string? token)
    {
        return !string.IsNullOrEmpty(token) && token.StartsWith(LegacyPrefix, StringComparison.Ordinal);
    }

    /// <summary>Os primeiros caracteres depois do prefixo, so para reconhecer o token na lista.</summary>
    public static string ExtractPrefix(string token)
    {
        var body = token.Length > Prefix.Length ? token[Prefix.Length..] : string.Empty;
        return body.Length > TokenPrefixLength ? body[..TokenPrefixLength] : body;
    }
}
