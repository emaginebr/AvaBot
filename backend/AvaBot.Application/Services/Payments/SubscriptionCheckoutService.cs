using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Inicio de uma assinatura (feature 032, T038/T050, research R6): POST agents/{id}/subscription. Primeira
/// assinatura, upgrade ou troca de mensal para anual. Cria uma assinatura nova em Pending (a atual segue intacta) e
/// a compra da primeira cobranca; o plano so muda na confirmacao (PaymentApplyService + SubscriptionService). No
/// cartao aprovado, ja na resposta. Separado do SubscriptionService porque depende do PaymentApplyService e do
/// AgentPlanService, que dependem do SubscriptionService.
/// Feature 035 (research R2/R3): no upgrade e na troca para anual, o credito dos dias restantes do periodo pago e
/// recalculado aqui (nunca vem da tela). A assinatura e criada no Asaas com o total com desconto (a primeira cobranca),
/// a AgentSubscription.Value guarda o preco cheio e a compra registra o preco cheio e o credito. O valor no Asaas volta
/// ao cheio na confirmacao (SubscriptionService.AfterSubscriptionPurchasePaidAsync).
/// </summary>
public class SubscriptionCheckoutService
{
    public const string PaidPlanRequiredMessage = "Escolha um plano pago. Para o Gratuito, cancele a assinatura.";
    public const string SameSubscriptionMessage = "O agente já tem a assinatura deste plano e ciclo.";
    public const string FirstChargePendingMessage = "A cobrança está sendo gerada. Esta tela atualiza sozinha.";

    // Evita duas assinaturas no clique duplo (por processo).
    private static readonly ConcurrentDictionary<long, SemaphoreSlim> AgentLocks = new();

    private readonly IAgentRepository<Agent> _agents;
    private readonly IUserRepository<User> _users;
    private readonly IAgentSubscriptionRepository<AgentSubscription> _subscriptions;
    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentPlanPolicy _policy;
    private readonly IAsaasAppService _asaas;
    private readonly AgentPlanService _plans;
    private readonly PaymentCustomerService _customers;
    private readonly PaymentApplyService _apply;
    private readonly PaymentCheckoutFactory _checkout;
    private readonly SavedCardService _savedCards;
    private readonly PaymentsSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<SubscriptionCheckoutService> _logger;
    // Feature 035: sem ele (testes antigos), a cobranca e sempre o preco cheio.
    private readonly IPlanChangeQuoteService? _quotes;

    public SubscriptionCheckoutService(
        IAgentRepository<Agent> agents,
        IUserRepository<User> users,
        IAgentSubscriptionRepository<AgentSubscription> subscriptions,
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentPlanPolicy policy,
        IAsaasAppService asaas,
        AgentPlanService plans,
        PaymentCustomerService customers,
        PaymentApplyService apply,
        PaymentCheckoutFactory checkout,
        SavedCardService savedCards,
        IOptions<PaymentsSettings> settings,
        TimeProvider time,
        ILogger<SubscriptionCheckoutService> logger,
        IPlanChangeQuoteService? quotes = null)
    {
        _agents = agents;
        _users = users;
        _subscriptions = subscriptions;
        _purchases = purchases;
        _policy = policy;
        _asaas = asaas;
        _plans = plans;
        _customers = customers;
        _apply = apply;
        _checkout = checkout;
        _savedCards = savedCards;
        _settings = settings.Value;
        _time = time;
        _logger = logger;
        _quotes = quotes;
    }

    /// <summary>
    /// Cria a assinatura e a primeira cobranca. So o dono. Lanca PaymentUnavailableException (503),
    /// PlanChangeConfirmationRequiredException (409 com lostFeatures), SubscriptionPendingConflictException (409 com o
    /// pendingPurchaseId), PaymentRefusedException (402), SavedCardUnavailableException (400) ou ArgumentException (400,
    /// mensagem fixa). Feature 034: saveCard tokeniza e salva o cartao com a assinatura criada (primeira cobranca aprovada,
    /// pendente ou ainda nao gerada; so a recusa imediata nao salva, research R10); useSavedCard assina no cartao salvo.
    /// </summary>
    public async Task<PaymentCheckoutInfo> StartAsync(long agentId, long userId, string? planKey, string? billingCycle, bool confirm,
        PaymentInfo? payment, string? remoteIp, CancellationToken cancellationToken = default)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        if (!_asaas.IsConfigured)
            throw new PaymentUnavailableException();

        var target = _policy.Catalog.Find(planKey);
        if (target == null || !target.Active || target.Key == PlanKeys.Free || AgentPurchaseService.Amount(target, BillingCycle.Monthly) <= 0)
            throw new ArgumentException(PaidPlanRequiredMessage);
        var cycle = PlanEnumNames.ParseBillingCycle(billingCycle)
            ?? throw new ArgumentException(AgentPlanService.BillingCycleRequiredMessage);

        var method = PaymentEnumNames.ParsePaymentMethod(payment?.Method)
            ?? throw new ArgumentException(TokenCheckoutService.PaymentMethodRequiredMessage);
        SavedCardService.EnsureValidCardInput(method, payment!.CreditCard, payment.CreditCardHolder, payment.SaveCard, payment.UseSavedCard);
        if (method == PaymentMethod.CreditCard && string.IsNullOrWhiteSpace(remoteIp))
            throw new ArgumentException(TokenCheckoutService.RemoteIpMessage);

        var gate = AgentLocks.GetOrAdd(agent.AgentId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var current = await _subscriptions.GetActiveByAgentAsync(agent.AgentId);
            if (current != null && current.PlanKey == target.Key && current.BillingCycle == cycle)
                throw new ArgumentException(SameSubscriptionMessage);

            await EnsureNoPendingSubscriptionAsync(agent.AgentId);

            // Mesma regra da feature 028: sem confirm, 409 com os recursos em uso que seriam desligados.
            var currentPlan = _policy.Get(agent);
            var lost = await _plans.LostFeaturesAsync(agent, currentPlan, target);
            if (lost.Count > 0 && !confirm)
                throw new PlanChangeConfirmationRequiredException(lost);

            var user = await _users.GetByIdAsync(userId)
                ?? throw new UnauthorizedAccessException("Usuario nao encontrado");
            var customerId = await EnsureCustomerAsync(user, payment.CpfCnpj, cancellationToken);

            // Feature 034: cartao salvo, tokenizacao nova ou cartao aberto (antes de criar a assinatura).
            var charge = method == PaymentMethod.CreditCard
                ? await _savedCards.PrepareAsync(user, payment.CreditCard, payment.CreditCardHolder, payment.SaveCard,
                    payment.UseSavedCard, remoteIp, cancellationToken)
                : null;

            var now = _time.GetUtcNow().UtcDateTime;
            var listAmount = AgentPurchaseService.Amount(target, cycle);
            // Feature 035 (research R2): credito recalculado no servidor; a previa so mostra.
            var quote = _quotes == null ? null : await _quotes.QuoteAsync(agent, target, cycle, current);
            var credit = quote is { ChargeNow: true } ? quote.ProrationCredit : 0m;
            var amount = quote is { ChargeNow: true } && credit > 0 ? quote.TotalAmount : listAmount;
            var dueDate = FirstDueDate(method, now);
            if (quote is { ChargeNow: true, FutureCredit: > 0 })
                _logger.LogInformation("Upgrade do agente {AgentId} para {Plan} ({Cycle}): credito inclui {Future} de compras com o periodo ainda nao comecado ({Purchases}); os lotes delas sao revogados na confirmacao.",
                    agent.AgentId, target.Key, cycle.ToKey(), quote.FutureCredit, string.Join(",", quote.FuturePurchaseIds));
            if (quote is { ChargeNow: true, DeferredCredit: > 0 })
                _logger.LogInformation("Upgrade do agente {AgentId} para {Plan} ({Cycle}): credito inclui {Deferred} de renovacoes pagas aguardando o vencimento ({Purchases}).",
                    agent.AgentId, target.Key, cycle.ToKey(), quote.DeferredCredit, string.Join(",", quote.DeferredPurchaseIds));
            if (quote is { ChargeNow: true, ExcessCredit: > 0 })
                _logger.LogWarning("Upgrade do agente {AgentId} para {Plan} ({Cycle}): credito {Credit} (renovacoes aguardando {Deferred}, periodos futuros {Future}) passa do preco {List}; total no minimo {Total} e {Excess} do credito se perde.",
                    agent.AgentId, target.Key, cycle.ToKey(), credit, quote.DeferredCredit, quote.FutureCredit, listAmount, amount, quote.ExcessCredit);

            var subscription = await _subscriptions.AddAsync(new AgentSubscription
            {
                AgentId = agent.AgentId,
                PlanKey = target.Key,
                BillingCycle = cycle,
                // Preco cheio do ciclo: as renovacoes cobram o valor cheio (FR-007).
                Value = listAmount,
                PaymentMethod = method,
                Status = AgentSubscriptionStatus.Pending,
                NextDueDate = dueDate,
                CreatedByUserId = userId,
                CreatedAt = now
            });

            var purchase = await _purchases.AddAsync(new AgentPurchase
            {
                AgentId = agent.AgentId,
                Type = AgentPurchaseService.Classify(currentPlan, target, agent.BillingCycle, cycle),
                FromPlanKey = currentPlan.Key,
                FromPlanName = currentPlan.Name,
                ToPlanKey = target.Key,
                ToPlanName = target.Name,
                BillingCycle = cycle,
                Amount = amount,
                // Feature 035 (R4): preco cheio e credito so quando houve desconto.
                ListAmount = credit > 0 ? listAmount : null,
                ProrationCredit = credit > 0 ? credit : null,
                Currency = PurchaseEnumNames.DefaultCurrency,
                PaymentStatus = PurchasePaymentStatus.Pending,
                PaymentMethod = method,
                AgentSubscriptionId = subscription.AgentSubscriptionId,
                DueDate = dueDate,
                UserId = userId,
                CreatedAt = now,
                PaidWithSavedCard = charge?.UsesSavedCard == true
            });
            purchase.Agent ??= agent;

            var request = new AsaasSubscriptionRequest
            {
                Customer = customerId,
                BillingType = SubscriptionService.ToAsaasBillingType(method),
                // Feature 035 (R3): a primeira cobranca sai com o desconto; o valor volta ao cheio na confirmacao.
                Value = amount,
                NextDueDate = dueDate.ToString("yyyy-MM-dd"),
                Cycle = SubscriptionService.ToAsaasCycle(cycle),
                Description = $"AvaBot: plano {target.Name} ({EmailNotificationService.CycleLabel(target, cycle)}) do agente {agent.Name}",
                ExternalReference = $"{SubscriptionService.SubscriptionReferencePrefix}{subscription.AgentSubscriptionId}"
            };
            if (charge != null)
            {
                charge.ApplyTo(request);
                request.RemoteIp = remoteIp;
            }

            AsaasSubscriptionInfo created;
            try
            {
                created = await CreateSubscriptionAsync(user, request, charge, cancellationToken);
            }
            catch (AsaasException ex)
            {
                charge?.Clear();
                await HandleCreateFailureAsync(subscription, purchase, method, ex, charge, cancellationToken);
                throw; // inalcancavel: HandleCreateFailureAsync sempre lanca
            }
            finally
            {
                // O cartao e o token so vivem nesta requisicao.
                request.CreditCard = null;
                request.CreditCardHolderInfo = null;
                request.CreditCardToken = null;
                charge?.ClearOpenCard();
            }

            subscription.GatewaySubscriptionId = created.Id;
            if (created.CreditCard != null)
            {
                subscription.CardBrand = PaymentApplyService.Truncate(created.CreditCard.CreditCardBrand, 20);
                subscription.CardLast4 = PaymentApplyService.Last4(created.CreditCard.CreditCardNumber);
            }
            if (charge != null && string.IsNullOrWhiteSpace(subscription.CardLast4))
            {
                // Assinatura com token: a bandeira e o final do cartao salvo ou da tokenizacao.
                subscription.CardBrand ??= PaymentApplyService.Truncate(charge.Brand, 20);
                subscription.CardLast4 = charge.KnownLast4;
            }
            await _subscriptions.UpdateAsync(subscription);

            // Feature 034 (research R10): a assinatura foi aceita (a recusa imediata lanca acima), entao o cartao e salvo
            // mesmo com a primeira cobranca pendente ou ainda nao gerada. A compra da primeira cobranca registra que o
            // salvou: se ela fechar sem pagamento, o PaymentApplyService.MarkAsync apaga o cartao.
            if (charge != null)
            {
                await _savedCards.CommitAsync(userId, charge, accepted: true, savedAt: purchase.CreatedAt);
                if (charge.CardSaved == true)
                {
                    purchase.SavedCardOnPurchase = true;
                    // Bandeira e final do cartao salvo, conferidos se a compra fechar sem pagamento (R10).
                    if (string.IsNullOrWhiteSpace(purchase.CardLast4) && !string.IsNullOrWhiteSpace(subscription.CardLast4))
                    {
                        purchase.CardBrand = subscription.CardBrand;
                        purchase.CardLast4 = subscription.CardLast4;
                    }
                    await _purchases.UpdateAsync(purchase);
                }
            }

            // Primeira cobranca: gerada pelo Asaas na criacao.
            var first = await ReadFirstPaymentAsync(created.Id, cancellationToken);
            string? message = null;
            if (first == null)
            {
                // O aviso PAYMENT_CREATED associa a cobranca pela assinatura (SubscriptionService).
                message = FirstChargePendingMessage;
            }
            else
            {
                purchase.GatewayPaymentId = first.Id;
                purchase.DueDate = PaymentApplyService.ParseDate(first.DueDate) ?? dueDate;
                if (first.CreditCard != null)
                {
                    purchase.CardBrand = PaymentApplyService.Truncate(first.CreditCard.CreditCardBrand, 20);
                    purchase.CardLast4 = PaymentApplyService.Last4(first.CreditCard.CreditCardNumber);
                }
                else if (subscription.CardLast4 != null)
                {
                    purchase.CardBrand = subscription.CardBrand;
                    purchase.CardLast4 = subscription.CardLast4;
                }
                purchase.StatusCheckedAt = now;
                await _purchases.UpdateAsync(purchase);

                if (AsaasPaymentStatus.IsPaid(first.Status))
                {
                    // Cartao aprovado na hora: ativa a assinatura e aplica o plano nesta requisicao.
                    try
                    {
                        await _apply.ApplyAsync(purchase, first);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError("Compra {PurchaseId} da assinatura {SubscriptionId} paga, mas a aplicacao falhou ({Error}); a conciliacao tenta de novo.",
                            purchase.AgentPurchaseId, subscription.AgentSubscriptionId, ex.GetType().Name);
                        message = TokenCheckoutService.ApplyPendingMessage;
                    }
                }
            }

            _logger.LogInformation("Assinatura {SubscriptionId} ({Plan}, {Cycle}, {Method}, {Value}, credito {Credit}) do agente {AgentId}: Asaas {AsaasId}, primeira cobranca {PaymentId} ({Status}), compra {PurchaseId}.",
                subscription.AgentSubscriptionId, target.Key, cycle.ToKey(), method.ToKey(), amount, credit, agent.AgentId, created.Id,
                first?.Id, first?.Status, purchase.AgentPurchaseId);

            var checkout = await _checkout.BuildAsync(purchase, first, message, cancellationToken);
            checkout.CardSaved = charge?.CardSaved;
            checkout.CardSavedMessage = charge?.CardSavedMessage;
            return checkout;
        }
        finally
        {
            gate.Release();
        }
    }

    // Assinatura pendente com a primeira cobranca em aberto: 409. Pendente sem cobranca em aberto (falha anterior): Failed.
    private async Task EnsureNoPendingSubscriptionAsync(long agentId)
    {
        var pending = await _subscriptions.GetPendingByAgentAsync(agentId);
        if (pending == null)
            return;

        var purchases = await _purchases.ListBySubscriptionAsync(pending.AgentSubscriptionId);
        var open = purchases.FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending);
        if (open != null && !string.IsNullOrWhiteSpace(open.GatewayPaymentId))
        {
            try
            {
                var remote = await _asaas.GetPaymentAsync(open.GatewayPaymentId);
                await _apply.SyncAsync(open, remote);
            }
            catch (AsaasException ex)
            {
                _logger.LogWarning("Consulta da primeira cobranca {PaymentId} falhou: {Status}", open.GatewayPaymentId, (int?)ex.StatusCode);
            }
        }

        var stillOpen = open != null && open.PaymentStatus == PurchasePaymentStatus.Pending;
        var recent = _time.GetUtcNow().UtcDateTime - pending.CreatedAt < TimeSpan.FromMinutes(5);
        if (stillOpen || (open == null && recent && purchases.Count == 0))
            throw new SubscriptionPendingConflictException(open?.AgentPurchaseId);

        // Nada mais a pagar: a assinatura pendente nao vale mais (SyncAsync ja a marca Failed quando fecha a compra).
        var refreshed = await _subscriptions.GetByIdAsync(pending.AgentSubscriptionId);
        if (refreshed is { Status: AgentSubscriptionStatus.Pending })
        {
            refreshed.Status = AgentSubscriptionStatus.Failed;
            await _subscriptions.UpdateAsync(refreshed);
            if (!string.IsNullOrWhiteSpace(refreshed.GatewaySubscriptionId))
            {
                try
                {
                    await _asaas.DeleteSubscriptionAsync(refreshed.GatewaySubscriptionId);
                }
                catch (AsaasException ex)
                {
                    _logger.LogWarning("Assinatura pendente {SubscriptionId} nao apagada no Asaas: HTTP {Status}.", refreshed.AgentSubscriptionId, (int?)ex.StatusCode);
                }
            }
        }
    }

    private async Task<AsaasPaymentInfo?> ReadFirstPaymentAsync(string asaasSubscriptionId, CancellationToken cancellationToken)
    {
        try
        {
            var list = await _asaas.ListSubscriptionPaymentsAsync(asaasSubscriptionId, cancellationToken);
            return list.Data
                .Where(p => !p.Deleted && !string.IsNullOrWhiteSpace(p.Id))
                .OrderBy(p => p.DueDate, StringComparer.Ordinal)
                .FirstOrDefault();
        }
        catch (AsaasException ex)
        {
            _logger.LogWarning("Cobrancas da assinatura {AsaasId} indisponiveis: HTTP {Status}.", asaasSubscriptionId, (int?)ex.StatusCode);
            return null;
        }
    }

    private async Task<string> EnsureCustomerAsync(User user, string? cpfCnpj, CancellationToken cancellationToken)
    {
        try
        {
            return await _customers.EnsureCustomerAsync(user, cpfCnpj, cancellationToken);
        }
        catch (AsaasException ex)
        {
            _logger.LogWarning("Cliente do Asaas do usuario {UserId} indisponivel: {Status}", user.UserId, (int?)ex.StatusCode);
            if (ex.IsBadRequest)
                throw new ArgumentException(TokenCheckoutService.PayerDataMessage);
            throw new PaymentUnavailableException();
        }
    }

    // Um cliente que nao existe mais no ambiente e recriado uma vez. O token pertence ao cliente antigo (feature 034):
    // o cartao salvo nao serve mais (o PaymentCustomerService o apaga) e o token novo volta ao cartao aberto.
    private async Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(User user, AsaasSubscriptionRequest request, CardCharge? charge,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _asaas.CreateSubscriptionAsync(request, cancellationToken);
        }
        catch (AsaasException ex) when (ex.IsInvalidCustomer)
        {
            await _customers.ForgetCustomerAsync(user);
            if (charge?.UsesSavedCard == true)
                throw;
            request.Customer = await EnsureCustomerAsync(user, null, cancellationToken);
            if (charge != null && charge.UsesToken && charge.FallBackToOpenCard())
                charge.ApplyTo(request);
            return await _asaas.CreateSubscriptionAsync(request, cancellationToken);
        }
    }

    // Cartao recusado: a assinatura nao e criada no Asaas; assinatura Failed e compra Refused (402).
    private async Task HandleCreateFailureAsync(AgentSubscription subscription, AgentPurchase purchase, PaymentMethod method,
        AsaasException ex, CardCharge? charge, CancellationToken cancellationToken)
    {
        var refused = method == PaymentMethod.CreditCard && ex.IsCardRefused;
        await _apply.MarkAsync(purchase, refused ? PurchasePaymentStatus.Refused : PurchasePaymentStatus.Canceled);

        var refreshed = await _subscriptions.GetByIdAsync(subscription.AgentSubscriptionId) ?? subscription;
        if (refreshed.Status == AgentSubscriptionStatus.Pending)
        {
            refreshed.Status = AgentSubscriptionStatus.Failed;
            await _subscriptions.UpdateAsync(refreshed);
        }

        if (refused)
        {
            _logger.LogInformation("Cartao recusado na assinatura {SubscriptionId} (compra {PurchaseId}, cartao salvo: {SavedCard}).",
                subscription.AgentSubscriptionId, purchase.AgentPurchaseId, charge?.UsesSavedCard == true);
            if (charge?.UsesSavedCard == true)
            {
                // Feature 034 (FR-008): o cartao salvo continua salvo.
                var checkout = await _checkout.BuildAsync(purchase, message: SavedCardService.SavedCardRefusedMessage,
                    cancellationToken: cancellationToken);
                throw new PaymentRefusedException(checkout, SavedCardService.SavedCardRefusedMessage);
            }
            throw new PaymentRefusedException(await _checkout.BuildAsync(purchase, cancellationToken: cancellationToken));
        }

        if (charge?.UsesSavedCard == true && ex.IsInvalidCustomer)
        {
            // O cliente do cartao salvo nao existe mais: o cartao ja foi apagado (ForgetCustomerAsync).
            throw new SavedCardUnavailableException();
        }

        _logger.LogWarning("Assinatura {SubscriptionId} nao criada no Asaas: HTTP {Status}, codigos {Codes}.",
            subscription.AgentSubscriptionId, (int?)ex.StatusCode, string.Join(",", ex.ErrorCodes));
        if (ex.IsBadRequest)
            throw new ArgumentException(method == PaymentMethod.CreditCard ? TokenCheckoutService.CardDataMessage : TokenCheckoutService.PayerDataMessage);
        throw new PaymentUnavailableException();
    }

    /// <summary>Primeiro vencimento em data de Brasilia: hoje no PIX e no cartao; hoje + BoletoDueDays no boleto (R6).</summary>
    private DateOnly FirstDueDate(PaymentMethod method, DateTime utcNow)
    {
        var today = DateOnly.FromDateTime(EmailFormatting.ToBrasilia(utcNow));
        return method == PaymentMethod.Boleto ? today.AddDays(Math.Max(1, _settings.BoletoDueDays)) : today;
    }
}
