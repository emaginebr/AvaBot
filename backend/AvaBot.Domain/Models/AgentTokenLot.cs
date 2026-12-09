using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>
/// Lote de tokens dos modelos da AvaBot (feature 033, research R5): um por pacote comprado e um por periodo de 30
/// dias do plano. A situacao (a liberar, ativo, esgotado, expirado) e derivada na leitura; so a revogacao e gravada.
/// Os enums TokenLotSource e TokenLotRevokeReason ficam no DTO, como os demais enums gravados (PurchaseType).
/// </summary>
public class AgentTokenLot
{
    public const int ExpiringSoonDays = 7;

    public long LotId { get; set; }
    public long AgentId { get; set; }
    public TokenLotSource Source { get; set; }
    /// <summary>Compra que gerou o lote (pacote ou pagamento do plano).</summary>
    public long? AgentPurchaseId { get; set; }
    /// <summary>So nos lotes do plano.</summary>
    public string? PlanKey { get; set; }
    /// <summary>Nome do plano da epoca.</summary>
    public string? PlanName { get; set; }
    public long TokensGranted { get; set; }
    public long TokensUsed { get; set; }
    /// <summary>UTC; "a liberar" enquanto StartsAt &gt; agora.</summary>
    public DateTime StartsAt { get; set; }
    /// <summary>UTC; o lote deixa de contar em ExpiresAt.</summary>
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public TokenLotRevokeReason? RevokeReason { get; set; }
    public DateTime CreatedAt { get; set; }

    public Agent? Agent { get; set; }
    public AgentPurchase? Purchase { get; set; }

    /// <summary>Restante bruto (recebidos - usados), sem considerar validade nem revogacao.</summary>
    public long Unused => Math.Max(0, TokensGranted - TokensUsed);

    public bool IsScheduled(DateTime nowUtc) => RevokedAt == null && StartsAt > nowUtc;

    /// <summary>Valido para consumo: nao revogado, ja liberado, nao vencido e com restante.</summary>
    public bool IsActive(DateTime nowUtc) =>
        RevokedAt == null && StartsAt <= nowUtc && ExpiresAt > nowUtc && TokensUsed < TokensGranted;

    /// <summary>Situacao derivada (data-model.md): refunded | replaced | scheduled | expired | exhausted | active.</summary>
    public string StatusAt(DateTime nowUtc)
    {
        if (RevokedAt != null)
            return RevokeReason == TokenLotRevokeReason.Replaced ? TokenLotEnumNames.Replaced : TokenLotEnumNames.Refunded;
        if (TokensUsed >= TokensGranted)
            return TokenLotEnumNames.Exhausted;
        if (StartsAt > nowUtc)
            return TokenLotEnumNames.Scheduled;
        if (ExpiresAt <= nowUtc)
            return TokenLotEnumNames.Expired;
        return TokenLotEnumNames.Active;
    }
}
