using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Conciliacao dos pagamentos (feature 032, T044, research R6/R7/R9). Cobre avisos perdidos do Asaas:
/// - a cada 10 minutos: compras Pending com mais de 5 minutos sao relidas no Asaas e aplicadas ou marcadas pela
///   mesma rotina dos avisos (PaymentApplyService);
/// - uma vez por dia, a partir das 06:00 UTC: cobrancas das assinaturas sem compra (renovacoes) e o nextDueDate no
///   Asaas (feature 033), avisos de agente congelado (o atraso nao leva mais ao Gratuito), fins de assinatura
///   cancelada e agentes em plano pago sem assinatura.
/// Cada item roda no proprio escopo e e tratado isoladamente: um erro nao para os outros. Sem Asaas:ApiKey, so a
/// parte que nao fala com o Asaas roda (fins de assinatura e agentes sem assinatura).
/// Feature 035 (research R3/R5): a cada rodada, aplica as renovacoes com downgrade pagas que aguardavam o vencimento
/// (apply_at); na rotina diaria, reaplica o valor cheio da assinatura se a primeira cobranca com credito o deixou menor.
/// </summary>
public class PaymentReconciliationService : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan PendingMinimumAge = TimeSpan.FromMinutes(5);
    public const int PendingBatchSize = 200;
    public const int DailyHourUtc = 6;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;
    private readonly ILogger<PaymentReconciliationService> _logger;
    private DateOnly? _lastDailyRun;

    public PaymentReconciliationService(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<PaymentReconciliationService> logger)
    {
        _scopeFactory = scopeFactory;
        _time = time;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Deixa a API subir antes da primeira rodada.
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync(stoppingToken);

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Uma rodada: as compras pendentes e, se for a hora e ainda nao rodou hoje, a rotina diaria. Nunca lanca.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ReconcilePendingAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Falha na conciliacao das compras pendentes: {Error}", ex.GetType().Name);
        }

        try
        {
            await ApplyScheduledRenewalsAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Falha ao aplicar as renovacoes aguardando o vencimento: {Error}", ex.GetType().Name);
        }

        var now = _time.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        if (now.Hour < DailyHourUtc || _lastDailyRun == today)
            return;

        try
        {
            await RunDailyAsync(cancellationToken);
            _lastDailyRun = today;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Falha na rotina diaria das assinaturas: {Error}", ex.GetType().Name);
        }
    }

    /// <summary>Compras Pending com mais de 5 minutos: relidas no Asaas e aplicadas ou marcadas.</summary>
    public async Task<int> ReconcilePendingAsync(CancellationToken cancellationToken)
    {
        List<long> ids;
        using (var scope = _scopeFactory.CreateScope())
        {
            if (!scope.ServiceProvider.GetRequiredService<IAsaasAppService>().IsConfigured)
                return 0;
            var purchases = scope.ServiceProvider.GetRequiredService<IAgentPurchaseRepository<AgentPurchase>>();
            var olderThan = _time.GetUtcNow().UtcDateTime - PendingMinimumAge;
            ids = (await purchases.ListPendingAsync(olderThan, PendingBatchSize)).Select(p => p.AgentPurchaseId).ToList();
        }

        var changed = 0;
        foreach (var id in ids)
        {
            if (cancellationToken.IsCancellationRequested)
                break;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var purchases = scope.ServiceProvider.GetRequiredService<IAgentPurchaseRepository<AgentPurchase>>();
                var asaas = scope.ServiceProvider.GetRequiredService<IAsaasAppService>();
                var apply = scope.ServiceProvider.GetRequiredService<PaymentApplyService>();

                var purchase = await purchases.GetByIdAsync(id);
                if (purchase is not { PaymentStatus: PurchasePaymentStatus.Pending } || string.IsNullOrWhiteSpace(purchase.GatewayPaymentId))
                    continue;

                var remote = await asaas.GetPaymentAsync(purchase.GatewayPaymentId, cancellationToken);
                var outcome = await apply.SyncAsync(purchase, remote);
                if (outcome == PaymentEventOutcomes.Applied)
                    changed++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Conciliacao da compra {PurchaseId} falhou: {Error}", id, ex.GetType().Name);
            }
        }

        if (changed > 0)
            _logger.LogInformation("Conciliacao: {Changed} de {Total} compras pendentes atualizadas.", changed, ids.Count);
        return changed;
    }

    /// <summary>
    /// Feature 035 (research R5): renovacoes pagas com apply_at vencido e ainda nao aplicadas. Num escopo proprio; nao
    /// depende do Asaas (so o reposicionamento do vencimento, depois, fala com ele).
    /// </summary>
    public async Task<int> ApplyScheduledRenewalsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var renewals = scope.ServiceProvider.GetRequiredService<IScheduledRenewalApplier>();
        return await renewals.ApplyDueScheduledRenewalsAsync(_time.GetUtcNow().UtcDateTime, cancellationToken);
    }

    /// <summary>Rotina diaria das assinaturas (T044 a/b/c). Cada item isolado.</summary>
    public async Task RunDailyAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        bool configured;
        List<long> current, overdue, ending, withoutSubscription;
        using (var scope = _scopeFactory.CreateScope())
        {
            var sp = scope.ServiceProvider;
            configured = sp.GetRequiredService<IAsaasAppService>().IsConfigured;
            var subscriptions = sp.GetRequiredService<IAgentSubscriptionRepository<AgentSubscription>>();
            var settings = sp.GetRequiredService<IOptions<PaymentsSettings>>().Value;

            current = configured ? (await subscriptions.ListCurrentAsync()).Select(s => s.AgentSubscriptionId).ToList() : new();
            overdue = configured
                ? (await subscriptions.ListOverdueAsync(DateOnly.FromDateTime(EmailFormatting.ToBrasilia(now)))).Select(s => s.AgentSubscriptionId).ToList()
                : new();
            ending = (await subscriptions.ListCanceledEndingAsync(now)).Select(s => s.AgentSubscriptionId).ToList();
            withoutSubscription = await subscriptions.ListAgentIdsWithoutSubscriptionAsync(PlanKeys.Free,
                now.AddDays(Math.Max(1, settings.SubscriptionInviteDays) + 1));
        }

        // Renovacoes sem aviso: cobrancas da assinatura que ainda nao tem compra.
        foreach (var id in current)
            await IsolatedAsync("cobrancas da assinatura", id, sp => SyncSubscriptionPaymentsAsync(sp, id, cancellationToken), cancellationToken);

        // (a) atrasos (feature 033): aviso de agente congelado e lembrete; sem volta ao Gratuito.
        foreach (var id in overdue)
            await IsolatedAsync("atraso da assinatura", id, async sp =>
            {
                var subscription = await sp.GetRequiredService<IAgentSubscriptionRepository<AgentSubscription>>().GetByIdAsync(id);
                if (subscription != null)
                    await sp.GetRequiredService<SubscriptionService>().ProcessOverdueAsync(subscription);
            }, cancellationToken);

        // (b) assinaturas canceladas com o periodo pago encerrado.
        foreach (var id in ending)
            await IsolatedAsync("fim da assinatura", id, async sp =>
            {
                var subscription = await sp.GetRequiredService<IAgentSubscriptionRepository<AgentSubscription>>().GetByIdAsync(id);
                if (subscription != null)
                    await sp.GetRequiredService<SubscriptionService>().ProcessCanceledEndingAsync(subscription);
            }, cancellationToken);

        // (c) agentes em plano pago sem assinatura (R9).
        foreach (var agentId in withoutSubscription)
            await IsolatedAsync("agente sem assinatura", agentId,
                sp => sp.GetRequiredService<SubscriptionService>().ProcessWithoutSubscriptionAsync(agentId), cancellationToken);

        _logger.LogInformation("Rotina diaria das assinaturas: {Current} ativas, {Overdue} em atraso, {Ending} canceladas no fim, {Without} agentes sem assinatura.",
            current.Count, overdue.Count, ending.Count, withoutSubscription.Count);
    }

    private async Task SyncSubscriptionPaymentsAsync(IServiceProvider sp, long subscriptionId, CancellationToken cancellationToken)
    {
        var subscriptions = sp.GetRequiredService<IAgentSubscriptionRepository<AgentSubscription>>();
        var purchases = sp.GetRequiredService<IAgentPurchaseRepository<AgentPurchase>>();
        var asaas = sp.GetRequiredService<IAsaasAppService>();
        var hook = sp.GetRequiredService<SubscriptionService>();
        var apply = sp.GetRequiredService<PaymentApplyService>();

        var subscription = await subscriptions.GetByIdAsync(subscriptionId);
        if (subscription is not { Status: AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue }
            || string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId))
            return;

        var list = await asaas.ListSubscriptionPaymentsAsync(subscription.GatewaySubscriptionId, cancellationToken);
        foreach (var payment in list.Data.Where(p => !p.Deleted && !string.IsNullOrWhiteSpace(p.Id)))
        {
            if (AsaasPaymentStatus.IsReversed(payment.Status) || await purchases.GetByGatewayPaymentIdAsync(payment.Id) != null)
                continue;

            var purchase = await hook.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, payment, cancellationToken);
            if (purchase == null)
                continue;
            var remote = await asaas.GetPaymentAsync(payment.Id, cancellationToken);
            await apply.SyncAsync(purchase, remote);
        }

        // Feature 033 (T028): a proxima cobranca no Asaas acompanha o fim do periodo (reaplica se divergir).
        var refreshed = await subscriptions.GetByIdAsync(subscriptionId);
        if (refreshed != null)
        {
            await hook.ReconcileNextDueDateAsync(refreshed, list.Data, cancellationToken);
            // Feature 035 (research R3): o valor volta ao cheio se a atualizacao da confirmacao falhou.
            await hook.ReconcileValueAsync(refreshed, cancellationToken);
        }
    }

    private async Task IsolatedAsync(string what, long id, Func<IServiceProvider, Task> work, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            await work(scope.ServiceProvider);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Rotina diaria ({What} {Id}) falhou: {Error}", what, id, ex.GetType().Name);
        }
    }
}
