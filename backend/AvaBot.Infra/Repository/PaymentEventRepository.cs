using Microsoft.EntityFrameworkCore;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>Avisos do Asaas (feature 032): a idempotencia e o indice unico ux_payment_events_event.</summary>
public class PaymentEventRepository : IPaymentEventRepository
{
    private readonly AvaBotContext _context;

    public PaymentEventRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<bool> TryAddAsync(string asaasEventId, string eventName, string? asaasPaymentId, string outcome, DateTime receivedAt)
    {
        // ON CONFLICT: dois avisos iguais ao mesmo tempo nao geram excecao nem processam duas vezes.
        var rows = await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO avabot_payment_events (asaas_event_id, event, asaas_payment_id, outcome, received_at)
            VALUES ({asaasEventId}, {eventName}, {asaasPaymentId}, {outcome}, {receivedAt})
            ON CONFLICT (asaas_event_id) DO NOTHING");
        return rows == 1;
    }

    public async Task UpdateOutcomeAsync(string asaasEventId, string outcome)
    {
        await _context.PaymentEvents
            .Where(e => e.AsaasEventId == asaasEventId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Outcome, outcome));
    }
}
