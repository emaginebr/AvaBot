using Microsoft.EntityFrameworkCore;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>Avisos do provedor de pagamentos (feature 032): a idempotencia e o indice unico ux_payment_events_event.</summary>
public class PaymentEventRepository : IPaymentEventRepository
{
    private readonly AvaBotContext _context;

    public PaymentEventRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<bool> TryAddAsync(string gatewayEventId, string eventName, string? gatewayPaymentId, string outcome, DateTime receivedAt)
    {
        // ON CONFLICT: dois avisos iguais ao mesmo tempo nao geram excecao nem processam duas vezes.
        var rows = await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO avabot_payment_events (gateway_event_id, event, gateway_payment_id, outcome, received_at)
            VALUES ({gatewayEventId}, {eventName}, {gatewayPaymentId}, {outcome}, {receivedAt})
            ON CONFLICT (gateway_event_id) DO NOTHING");
        return rows == 1;
    }

    public async Task UpdateOutcomeAsync(string gatewayEventId, string outcome)
    {
        await _context.PaymentEvents
            .Where(e => e.GatewayEventId == gatewayEventId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Outcome, outcome));
    }
}
