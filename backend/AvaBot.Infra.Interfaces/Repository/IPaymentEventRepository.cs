namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Avisos do provedor de pagamentos ja recebidos (feature 032, research R7): idempotencia por gateway_event_id.</summary>
public interface IPaymentEventRepository
{
    /// <summary>
    /// Grava o aviso (INSERT ... ON CONFLICT DO NOTHING). Devolve false se o mesmo gateway_event_id ja existe.
    /// </summary>
    Task<bool> TryAddAsync(string gatewayEventId, string eventName, string? gatewayPaymentId, string outcome, DateTime receivedAt);

    /// <summary>Grava o resultado do processamento.</summary>
    Task UpdateOutcomeAsync(string gatewayEventId, string outcome);
}
