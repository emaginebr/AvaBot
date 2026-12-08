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
/// Compra de pacote de tokens com pagamento (feature 032, T024/T032/T050): PIX, boleto ou cartao de credito sem
/// sair do painel. O credito so entra na confirmacao (PaymentApplyService). Do cartao, so a bandeira e o final
/// devolvidos pelo Asaas sao gravados; o objeto do cartao nunca vai para log, banco ou excecao.
/// </summary>
public class TokenCheckoutService
{
    public const string PaymentMethodRequiredMessage = "Escolha a forma de pagamento.";
    public const string CardRequiredMessage = "Informe os dados do cartão.";
    public const string CardDataMessage = "Não foi possível processar o cartão. Confira os dados.";
    public const string PayerDataMessage = "Não foi possível gerar a cobrança. Confira o CPF ou CNPJ e os dados do pagador.";
    public const string RemoteIpMessage = "Não foi possível identificar a origem da requisição.";
    public const string ApplyPendingMessage = "Pagamento aprovado. A liberação será concluída em instantes.";

    // Evita duas cobrancas no clique duplo (por processo).
    private static readonly ConcurrentDictionary<long, SemaphoreSlim> AgentLocks = new();

    private readonly IAgentRepository<Agent> _agents;
    private readonly IUserRepository<User> _users;
    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentPlanPolicy _policy;
    private readonly IAsaasAppService _asaas;
    private readonly TokenPricing _pricing;
    private readonly PaymentCustomerService _customers;
    private readonly PaymentApplyService _apply;
    private readonly PaymentCheckoutFactory _checkout;
    private readonly PaymentsSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<TokenCheckoutService> _logger;

    public TokenCheckoutService(
        IAgentRepository<Agent> agents,
        IUserRepository<User> users,
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentPlanPolicy policy,
        IAsaasAppService asaas,
        TokenPricing pricing,
        PaymentCustomerService customers,
        PaymentApplyService apply,
        PaymentCheckoutFactory checkout,
        IOptions<PaymentsSettings> settings,
        TimeProvider time,
        ILogger<TokenCheckoutService> logger)
    {
        _agents = agents;
        _users = users;
        _purchases = purchases;
        _policy = policy;
        _asaas = asaas;
        _pricing = pricing;
        _customers = customers;
        _apply = apply;
        _checkout = checkout;
        _settings = settings.Value;
        _time = time;
        _logger = logger;
    }

    /// <summary>Pagamento ligado, formas aceitas e valor minimo (GET /plans).</summary>
    public PaymentsAvailabilityInfo GetAvailability() => new()
    {
        Enabled = _asaas.IsConfigured,
        Methods = _asaas.IsConfigured
            ? new List<string> { PaymentEnumNames.Pix, PaymentEnumNames.Boleto, PaymentEnumNames.CreditCard }
            : new List<string>(),
        MinimumChargeBrl = _pricing.MinimumChargeBrl
    };

    /// <summary>Acrescenta ao catalogo o preco dos pacotes e a disponibilidade do pagamento.</summary>
    public PlanCatalogInfo DecorateCatalog(PlanCatalogInfo catalog)
    {
        catalog.TokenPackPrices = _pricing.List(catalog.TokenPacks);
        catalog.Payments = GetAvailability();
        return catalog;
    }

    /// <summary>
    /// Cria a compra e a cobranca. So o dono. Lanca PaymentUnavailableException (503), PaymentPendingConflictException
    /// (409, com o checkout da pendente), PaymentRefusedException (402) ou ArgumentException (400, mensagem fixa).
    /// </summary>
    public async Task<PaymentCheckoutInfo> StartAsync(long agentId, long userId, long tokens, PaymentInfo? payment, string? remoteIp,
        CancellationToken cancellationToken = default)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        if (!_asaas.IsConfigured)
            throw new PaymentUnavailableException();
        if (tokens <= 0 || !_policy.Catalog.TokenPacks.Contains(tokens))
            throw new ArgumentException(TokenPackService.InvalidPackMessage);
        if (!_pricing.IsAvailable(tokens))
            throw new ArgumentException(_pricing.BelowMinimumMessage);

        var method = PaymentEnumNames.ParsePaymentMethod(payment?.Method)
            ?? throw new ArgumentException(PaymentMethodRequiredMessage);
        if (method == PaymentMethod.CreditCard)
        {
            if (payment!.CreditCard == null || payment.CreditCardHolder == null)
                throw new ArgumentException(CardRequiredMessage);
            if (string.IsNullOrWhiteSpace(remoteIp))
                throw new ArgumentException(RemoteIpMessage);
        }

        var gate = AgentLocks.GetOrAdd(agent.AgentId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureNoPendingPackAsync(agent.AgentId, tokens, cancellationToken);

            var user = await _users.GetByIdAsync(userId)
                ?? throw new UnauthorizedAccessException("Usuario nao encontrado");
            var customerId = await EnsureCustomerAsync(user, payment!.CpfCnpj, cancellationToken);

            var now = _time.GetUtcNow().UtcDateTime;
            var price = _pricing.PriceBrl(tokens);
            var dueDate = DueDateFor(method, now);
            var purchase = await _purchases.AddAsync(new AgentPurchase
            {
                AgentId = agent.AgentId,
                Type = PurchaseType.TokenPack,
                Tokens = tokens,
                Amount = price,
                Currency = PurchaseEnumNames.DefaultCurrency,
                PaymentStatus = PurchasePaymentStatus.Pending,
                PaymentMethod = method,
                DueDate = dueDate,
                UserId = userId,
                CreatedAt = now
            });
            purchase.Agent ??= agent;

            var request = new AsaasPaymentRequest
            {
                Customer = customerId,
                BillingType = method switch
                {
                    PaymentMethod.Boleto => AsaasBillingType.BOLETO,
                    PaymentMethod.CreditCard => AsaasBillingType.CREDIT_CARD,
                    _ => AsaasBillingType.PIX
                },
                Value = price,
                DueDate = dueDate.ToString("yyyy-MM-dd"),
                Description = $"AvaBot: {EmailFormatting.FormatNumber(tokens)} tokens para o agente {agent.Name}",
                ExternalReference = $"{PaymentWebhookService.PurchaseReferencePrefix}{purchase.AgentPurchaseId}"
            };
            if (method == PaymentMethod.CreditCard)
            {
                request.CreditCard = PaymentCardRules.ToAsaas(payment.CreditCard!);
                request.CreditCardHolderInfo = PaymentCardRules.ToAsaas(payment.CreditCardHolder!);
                request.RemoteIp = remoteIp;
            }

            AsaasPaymentInfo created;
            try
            {
                created = await CreatePaymentAsync(user, request, cancellationToken);
            }
            catch (AsaasException ex)
            {
                await HandleCreateFailureAsync(purchase, method, ex, cancellationToken);
                throw; // inalcancavel: HandleCreateFailureAsync sempre lanca
            }
            finally
            {
                // O cartao so vive nesta requisicao.
                request.CreditCard = null;
                request.CreditCardHolderInfo = null;
            }

            purchase.AsaasPaymentId = created.Id;
            purchase.DueDate = PaymentApplyService.ParseDate(created.DueDate) ?? dueDate;
            if (created.CreditCard != null)
            {
                purchase.CardBrand = PaymentApplyService.Truncate(created.CreditCard.CreditCardBrand, 20);
                purchase.CardLast4 = PaymentApplyService.Last4(created.CreditCard.CreditCardNumber);
            }
            purchase.StatusCheckedAt = now;
            await _purchases.UpdateAsync(purchase);

            _logger.LogInformation("Compra {PurchaseId} de {Tokens} tokens ({Method}, {Value}) do agente {AgentId}: cobranca {PaymentId} com status {Status}.",
                purchase.AgentPurchaseId, tokens, method.ToKey(), price, agent.AgentId, created.Id, created.Status);

            string? message = null;
            if (AsaasPaymentStatus.IsPaid(created.Status))
            {
                // Cartao aprovado na hora: a resposta da criacao vem do proprio Asaas.
                try
                {
                    await _apply.ApplyAsync(purchase, created);
                }
                catch (Exception ex)
                {
                    _logger.LogError("Compra {PurchaseId} paga, mas a aplicacao falhou ({Error}); a conciliacao tenta de novo.",
                        purchase.AgentPurchaseId, ex.GetType().Name);
                    message = ApplyPendingMessage;
                }
            }

            return await _checkout.BuildAsync(purchase, created, message, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    // Compra pendente do mesmo pacote: atualiza pelo Asaas e, se continuar pendente, responde 409 com ela.
    private async Task EnsureNoPendingPackAsync(long agentId, long tokens, CancellationToken cancellationToken)
    {
        var pending = await _purchases.GetPendingTokenPackAsync(agentId, tokens);
        if (pending == null)
            return;

        if (string.IsNullOrWhiteSpace(pending.AsaasPaymentId))
        {
            // Criacao interrompida antes de gravar a cobranca: o aviso ainda pode associar pelo externalReference.
            if (_time.GetUtcNow().UtcDateTime - pending.CreatedAt > TimeSpan.FromMinutes(5))
            {
                await _apply.MarkAsync(pending, PurchasePaymentStatus.Canceled);
                return;
            }
        }
        else
        {
            try
            {
                var remote = await _asaas.GetPaymentAsync(pending.AsaasPaymentId, cancellationToken);
                await _apply.SyncAsync(pending, remote);
            }
            catch (AsaasException ex)
            {
                _logger.LogWarning("Consulta da cobranca pendente {PaymentId} falhou: {Status}", pending.AsaasPaymentId, (int?)ex.StatusCode);
            }
            if (pending.PaymentStatus != PurchasePaymentStatus.Pending)
                return;
        }

        var checkout = await _checkout.BuildAsync(pending, cancellationToken: cancellationToken);
        throw new PaymentPendingConflictException(checkout);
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
                throw new ArgumentException(PayerDataMessage);
            throw new PaymentUnavailableException();
        }
    }

    // Um cliente que nao existe mais no ambiente e recriado uma vez.
    private async Task<AsaasPaymentInfo> CreatePaymentAsync(User user, AsaasPaymentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await _asaas.CreatePaymentAsync(request, cancellationToken);
        }
        catch (AsaasException ex) when (ex.IsInvalidCustomer)
        {
            await _customers.ForgetCustomerAsync(user);
            request.Customer = await EnsureCustomerAsync(user, null, cancellationToken);
            return await _asaas.CreatePaymentAsync(request, cancellationToken);
        }
    }

    private async Task HandleCreateFailureAsync(AgentPurchase purchase, PaymentMethod method, AsaasException ex, CancellationToken cancellationToken)
    {
        if (method == PaymentMethod.CreditCard && ex.IsCardRefused)
        {
            await _apply.MarkAsync(purchase, PurchasePaymentStatus.Refused);
            _logger.LogInformation("Cartao recusado na compra {PurchaseId}.", purchase.AgentPurchaseId);
            throw new PaymentRefusedException(await _checkout.BuildAsync(purchase, cancellationToken: cancellationToken));
        }

        await _apply.MarkAsync(purchase, PurchasePaymentStatus.Canceled);
        _logger.LogWarning("Cobranca da compra {PurchaseId} nao criada: HTTP {Status}, codigos {Codes}.",
            purchase.AgentPurchaseId, (int?)ex.StatusCode, string.Join(",", ex.ErrorCodes));

        if (ex.IsBadRequest)
            throw new ArgumentException(method == PaymentMethod.CreditCard ? CardDataMessage : PayerDataMessage);
        throw new PaymentUnavailableException();
    }

    /// <summary>
    /// Vencimento em data de Brasilia: PIX = agora + PixExpirationHours; boleto = hoje + BoletoDueDays; cartao = hoje.
    /// </summary>
    private DateOnly DueDateFor(PaymentMethod method, DateTime utcNow)
    {
        var local = EmailFormatting.ToBrasilia(utcNow);
        var due = method switch
        {
            PaymentMethod.Pix => local.AddHours(Math.Max(1, _settings.PixExpirationHours)),
            PaymentMethod.Boleto => local.AddDays(Math.Max(1, _settings.BoletoDueDays)),
            _ => local
        };
        return DateOnly.FromDateTime(due);
    }
}
