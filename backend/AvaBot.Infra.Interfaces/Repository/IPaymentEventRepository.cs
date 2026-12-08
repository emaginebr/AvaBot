namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Avisos do Asaas ja recebidos (feature 032, research R7): idempotencia por asaas_event_id.</summary>
public interface IPaymentEventRepository
{
    /// <summary>
    /// Grava o aviso (INSERT ... ON CONFLICT DO NOTHING). Devolve false se o mesmo asaas_event_id ja existe.
    /// </summary>
    Task<bool> TryAddAsync(string asaasEventId, string eventName, string? asaasPaymentId, string outcome, DateTime receivedAt);

    /// <summary>Grava o resultado do processamento.</summary>
    Task UpdateOutcomeAsync(string asaasEventId, string outcome);
}
