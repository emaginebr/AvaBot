namespace AvaBot.Domain.Models;

/// <summary>
/// Cartao de credito salvo da conta (feature 034, data-model): no maximo um por usuario. Guarda so o token do provedor de pagamentos
/// (creditCardToken) cifrado com o ISecretProtector, a bandeira, o final e o cliente do provedor que gerou o token.
/// Numero, validade e CVV nunca sao gravados. O token nunca sai da API nem vai para log.
/// </summary>
public class UserSavedCard
{
    public long SavedCardId { get; set; }
    public long UserId { get; set; }
    /// <summary>Cliente do provedor de pagamentos que gerou o token: o token so vale com ele (research R3).</summary>
    public string GatewayCustomerId { get; set; } = string.Empty;
    /// <summary>creditCardToken cifrado (ISecretProtector).</summary>
    public string TokenEncrypted { get; set; } = string.Empty;
    /// <summary>Bandeira normalizada (ex.: MASTERCARD).</summary>
    public string Brand { get; set; } = string.Empty;
    /// <summary>Os 4 ultimos digitos.</summary>
    public string Last4 { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    /// <summary>Muda na substituicao.</summary>
    public DateTime UpdatedAt { get; set; }

    public User? User { get; set; }

    public override string ToString() => $"UserSavedCard({UserId}, {Brand} {Last4})";
}
