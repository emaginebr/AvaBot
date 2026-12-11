namespace AvaBot.Domain.Models;

public class User
{
    public long UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public int Status { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Feature 032: CPF ou CNPJ do pagador, so digitos (11 ou 14). Devolvido sempre mascarado.</summary>
    public string? CpfCnpj { get; set; }
    /// <summary>Feature 032: cliente no provedor de pagamentos do ambiente atual.</summary>
    public string? GatewayCustomerId { get; set; }

    /// <summary>Feature 036: data da confirmacao do e-mail. Nula = e-mail ainda nao confirmado.</summary>
    public DateTime? EmailVerifiedAt { get; set; }

    public ICollection<Agent> Agents { get; set; } = new List<Agent>();

    public bool IsActive => Status == 1;

    /// <summary>Feature 036: a conta so entra no painel com o e-mail confirmado.</summary>
    public bool IsEmailVerified => EmailVerifiedAt != null;

    // O e-mail e a identidade da conta: comparado sem caixa e sem espacos nas pontas (FR-002).
    public static string NormalizeEmail(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();
}
