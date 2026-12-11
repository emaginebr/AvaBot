using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Monta os servicos de pagamento da feature 032 sobre repositorios falsos (compras e assinaturas em memoria, com a
/// semantica dos UPDATEs atomicos) e mocks. Todos os loggers escrevem no mesmo LogSink, para os testes de
/// vazamento conferirem o que foi logado.
/// </summary>
public sealed class PaymentTestContext
{
    public const long AgentId = 12;
    public const long OwnerId = 7;
    public const long MemberId = 55;
    public const string ValidCpf = "52998224725";
    public const string ValidCnpj = "11222333000181";
    public const string RemoteIp = "200.100.50.25";

    /// <summary>2026-12-08 15:00 UTC = 12:00 em Brasilia.</summary>
    public static readonly DateTime Now = new(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc);

    public FixedTimeProvider Time { get; } = new() { Now = new DateTimeOffset(Now) };
    public LogSink Logs { get; } = new();
    /// <summary>
    /// Catalogo com os precos fixos dos cenarios de pagamento (Pro 490, Business 990, Business + BI 1990), para os
    /// valores das cobrancas nao dependerem do preco de vitrine (feature 033 mudou os padroes para 199/399/990).
    /// </summary>
    public PlansSettings Plans { get; } = WithScenarioPrices(PlansSettings.CreateDefault());

    private static PlansSettings WithScenarioPrices(PlansSettings plans)
    {
        plans.Find(PlanKeys.Pro)!.MonthlyPrice = 490;
        plans.Find(PlanKeys.Business)!.MonthlyPrice = 990;
        plans.Find(PlanKeys.BusinessBI)!.MonthlyPrice = 1990;
        return plans;
    }
    public PaymentsSettings Payments { get; } = new();

    public Mock<IAgentRepository<Agent>> Agents { get; } = new();
    public Mock<IUserRepository<User>> Users { get; } = new();
    public FakePurchaseRepository Purchases { get; } = new();
    public FakeSubscriptionRepository Subscriptions { get; } = new();
    public Mock<IAgentPlanChangeRepository<AgentPlanChange>> PlanChanges { get; } = new();
    public Mock<IAgentTokenBalanceRepository<AgentTokenBalance>> Balances { get; } = new();
    /// <summary>Feature 033: lotes de tokens em memoria (a regra de consumo e coberta pelo TokenQuotaServiceTest).</summary>
    public FakeTokenLotRepository TokenLotRepo { get; } = new();
    public Mock<IAgentImageRepository<AgentImage>> Images { get; } = new();
    public Mock<IAgentTokenPackRepository<AgentTokenPack>> TokenPackRepo { get; } = new();
    public Mock<IEmailNotificationService> Emails { get; } = new();
    public Mock<IUnitOfWork> UnitOfWork { get; } = new();
    public Mock<IPaymentEventRepository> Events { get; } = new();
    public Mock<IAsaasAppService> AsaasMock { get; } = new();
    /// <summary>Feature 034: cartao salvo (sem cartao por padrao).</summary>
    public Mock<IUserSavedCardRepository<UserSavedCard>> SavedCardRepo { get; } = new();
    /// <summary>Feature 034: cifra reversivel de teste ("enc:" + texto).</summary>
    public Mock<ISecretProtector> Protector { get; } = new();

    /// <summary>Quando preenchido antes de usar o Apply, substitui o SubscriptionService como hook.</summary>
    public Mock<ISubscriptionPaymentHook>? HookMock { get; set; }

    public IAsaasAppService Asaas { get; private set; }
    public FakeHttpHandler? Http { get; private set; }

    public Agent Agent { get; }
    public User Owner { get; }
    public User Member { get; }

    /// <summary>
    /// Saldo dos lotes ativos usado no email de compra de tokens (feature 033: substitui o saldo avulso). Antes de
    /// cada compra os testes partem deste saldo, num lote comprado ja existente.
    /// </summary>
    public long ExtraBalance { get; set; } = 7_000_000;

    public List<string> UserBillingUpdates { get; } = new();

    public PaymentTestContext(bool asaasConfigured = true)
    {
        Asaas = AsaasMock.Object;
        AsaasMock.SetupGet(a => a.IsConfigured).Returns(asaasConfigured);

        Owner = new User { UserId = OwnerId, Name = "Rodrigo", Email = "dono@exemplo.com" };
        Member = new User { UserId = MemberId, Name = "Membro", Email = "membro@exemplo.com" };
        Agent = new Agent
        {
            AgentId = AgentId,
            OwnerUserId = OwnerId,
            Name = "Loja Azul",
            Slug = "loja-azul",
            PlanKey = PlanKeys.Free,
            BillingCycle = BillingCycle.Monthly,
            PlanStartedAt = Now.AddDays(-10),
            PlanRenewsAt = Now.AddDays(20)
        };

        Agents.Setup(r => r.GetByIdAsync(AgentId)).ReturnsAsync(() => Agent);
        Agents.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(() => Agent);
        Agents.Setup(r => r.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(() => Agent);
        Agents.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        Users.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync(() => Owner);
        Users.Setup(r => r.GetByIdAsync(MemberId)).ReturnsAsync(() => Member);
        Users.Setup(r => r.UpdateBillingAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>()))
            .Callback<long, string?, string?>((id, cpf, customer) => UserBillingUpdates.Add($"{id}|{cpf}|{customer}"))
            .Returns(Task.CompletedTask);

        PlanChanges.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).ReturnsAsync((AgentPlanChange c) => c);
        Images.Setup(r => r.GetHashAsync(It.IsAny<long>())).ReturnsAsync((string?)null);
        TokenPackRepo.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).ReturnsAsync((AgentTokenPack p) => p);
        TokenLotRepo.BaseAvailable = () => ExtraBalance;
        UnitOfWork.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>())).Returns((Func<Task> work) => work());
        SavedCardRepo.Setup(r => r.GetByUserAsync(It.IsAny<long>())).ReturnsAsync((UserSavedCard?)null);
        SavedCardRepo.Setup(r => r.DeleteByUserAsync(It.IsAny<long>())).ReturnsAsync(false);
        SavedCardRepo.Setup(r => r.DeleteByUserIfNotUpdatedAfterAsync(It.IsAny<long>(), It.IsAny<DateTime>())).ReturnsAsync(false);
        SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>())).ReturnsAsync((UserSavedCard c) => c);
        Protector.Setup(p => p.Protect(It.IsAny<string>())).Returns((string plain) => "enc:" + plain);
        Protector.Setup(p => p.Unprotect(It.IsAny<string>())).Returns((string cipher) => cipher.StartsWith("enc:") ? cipher[4..] : cipher);
        Events.Setup(e => e.TryAddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<DateTime>()))
            .ReturnsAsync(true);
    }

    public ILogger<T> Logger<T>() => new ListLogger<T>(Logs);

    /// <summary>Troca o mock do Asaas pelo AsaasAppService real, falando com um HttpMessageHandler falso.</summary>
    public FakeHttpHandler UseRealAsaas(Func<HttpRequestMessage, string?, HttpResponseMessage> respond)
    {
        Http = new FakeHttpHandler(respond);
        var settings = new AsaasSettings { ApiKey = "$aact_hmlg_chave-de-teste", WebhookToken = "whk" };
        var client = new HttpClient(Http) { BaseAddress = new Uri(settings.ResolveApiUrl()) };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(AsaasAppService.HTTP_CLIENT_NAME)).Returns(client);
        // PDF do boleto (feature 038): cliente nomeado proprio, sem BaseAddress e sem redirecionamento automatico.
        factory.Setup(f => f.CreateClient(AsaasAppService.BANK_SLIP_HTTP_CLIENT_NAME))
            .Returns(new HttpClient(Http, disposeHandler: false));
        Asaas = new AsaasAppService(factory.Object, Options.Create(settings), Logger<AsaasAppService>());
        return Http;
    }

    // ---------- Servicos (montados sob demanda, uma instancia por contexto) ----------

    private IAgentPlanPolicy? _policy;
    public IAgentPlanPolicy Policy => _policy ??= new AgentPlanPolicy(Options.Create(Plans), Logger<AgentPlanPolicy>());

    private TokenPricing? _pricing;
    public TokenPricing Pricing => _pricing ??= new TokenPricing(Options.Create(Payments));

    private PaymentCustomerService? _customers;
    public PaymentCustomerService Customers => _customers ??= new PaymentCustomerService(Users.Object, Asaas, SavedCardRepo.Object,
        Logger<PaymentCustomerService>());

    private SavedCardService? _savedCards;
    public SavedCardService SavedCards => _savedCards ??= new SavedCardService(SavedCardRepo.Object, Asaas, Protector.Object,
        Logger<SavedCardService>());

    private PaymentCheckoutFactory? _checkout;
    public PaymentCheckoutFactory Checkout => _checkout ??= new PaymentCheckoutFactory(Asaas, Logger<PaymentCheckoutFactory>());

    private TokenLotService? _tokenLots;
    public TokenLotService TokenLots => _tokenLots ??= new TokenLotService(
        TokenLotRepo, Agents.Object, Options.Create(Payments), Time, Logger<TokenLotService>());

    private AgentFreezeService? _freeze;
    // Feature 035: o freeze aplica a renovacao paga que aguardava o vencimento (SubscriptionService).
    public AgentFreezeService Freeze => _freeze ??= new AgentFreezeService(Subscriptions, Policy, Time, SubscriptionService);

    private PlanChangeQuoteService? _quotes;
    /// <summary>Feature 035: cotacao da troca de plano (tipo, credito proporcional e efeito).</summary>
    public PlanChangeQuoteService Quotes => _quotes ??= new PlanChangeQuoteService(
        TokenLotRepo, Purchases, Policy, Freeze, Options.Create(Payments), Time);

    private SubscriptionService? _subscriptionService;
    public SubscriptionService SubscriptionService => _subscriptionService ??= new SubscriptionService(
        Agents.Object, Users.Object, Subscriptions, Purchases, PlanChanges.Object, TokenLots, Policy, Asaas, Emails.Object,
        UnitOfWork.Object, SavedCards, Options.Create(Payments), Time, Logger<SubscriptionService>());

    private AgentPlanService? _plans;
    public AgentPlanService PlanService => _plans ??= new AgentPlanService(
        Agents.Object, PlanChanges.Object, Balances.Object, Images.Object, Policy, new AgentPurchaseService(Purchases, Agents.Object),
        Users.Object, Emails.Object, Logger<AgentPlanService>(), () => Time.UtcNow, UnitOfWork.Object, SubscriptionService, TokenLots, Freeze,
        Quotes);

    private TokenPackService? _tokenPacks;
    public TokenPackService TokenPacks => _tokenPacks ??= new TokenPackService(Agents.Object, TokenPackRepo.Object, Logger<TokenPackService>());

    private PaymentApplyService? _apply;
    public PaymentApplyService Apply => _apply ??= new PaymentApplyService(
        Purchases, Agents.Object, Users.Object, TokenLots, TokenPacks, PlanService,
        HookMock?.Object ?? SubscriptionService, Emails.Object, UnitOfWork.Object, SavedCards, Time, Logger<PaymentApplyService>());

    private PaymentWebhookService? _webhook;
    public PaymentWebhookService Webhook => _webhook ??= new PaymentWebhookService(
        Events.Object, Purchases, Asaas, Apply, HookMock?.Object ?? SubscriptionService, Time, Logger<PaymentWebhookService>());

    private PaymentQueryService? _query;
    public PaymentQueryService Query => _query ??= new PaymentQueryService(Purchases, Agents.Object, Asaas, Apply, Checkout, Time,
        Logger<PaymentQueryService>());

    private TokenCheckoutService? _tokenCheckout;
    public TokenCheckoutService TokenCheckout => _tokenCheckout ??= new TokenCheckoutService(
        Agents.Object, Users.Object, Purchases, Policy, Asaas, Pricing, Customers, Apply, Checkout, SavedCards, Options.Create(Payments), Time,
        Logger<TokenCheckoutService>());

    private BoletoDownloadService? _boletoDownload;
    /// <summary>Feature 038: PDF do boleto baixado pela API.</summary>
    public BoletoDownloadService BoletoDownload => _boletoDownload ??= new BoletoDownloadService(
        Purchases, Agents.Object, Asaas, Logger<BoletoDownloadService>());

    private SubscriptionCheckoutService? _subscriptionCheckout;
    public SubscriptionCheckoutService SubscriptionCheckout => _subscriptionCheckout ??= new SubscriptionCheckoutService(
        Agents.Object, Users.Object, Subscriptions, Purchases, Policy, Asaas, PlanService, Customers, Apply, Checkout, SavedCards,
        Options.Create(Payments), Time, Logger<SubscriptionCheckoutService>(), Quotes);

    // ---------- Dados de apoio ----------

    public AgentPurchase SeedTokenPurchase(long tokens = 5_000_000, decimal amount = 24.75m,
        PurchasePaymentStatus status = PurchasePaymentStatus.Pending, PaymentMethod method = PaymentMethod.Pix,
        string? paymentId = "pay_100", DateTime? createdAt = null) =>
        Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId,
            Type = PurchaseType.TokenPack,
            Tokens = tokens,
            Amount = amount,
            PaymentStatus = status,
            PaymentMethod = method,
            GatewayPaymentId = paymentId,
            UserId = OwnerId,
            CreatedAt = createdAt ?? Now.AddMinutes(-10),
            Agent = Agent
        });

    public AgentSubscription SeedSubscription(string planKey = PlanKeys.Business, BillingCycle cycle = BillingCycle.Monthly,
        AgentSubscriptionStatus status = AgentSubscriptionStatus.Active, string? gatewayId = "sub_1",
        PaymentMethod method = PaymentMethod.CreditCard, decimal? value = null) =>
        Subscriptions.Seed(new AgentSubscription
        {
            AgentId = AgentId,
            GatewaySubscriptionId = gatewayId,
            PlanKey = planKey,
            BillingCycle = cycle,
            Value = value ?? AgentPurchaseService.Amount(Plans.Find(planKey)!, cycle),
            PaymentMethod = method,
            Status = status,
            CreatedAt = Now.AddDays(-40),
            Agent = Agent
        });

    /// <summary>
    /// Feature 034: cartao salvo em memoria, com a semantica do repositorio (um por usuario; o UPSERT usa o updated_at
    /// informado; o DELETE condicional so apaga com updated_at &lt;= o limite).
    /// </summary>
    public Dictionary<long, UserSavedCard> UseSavedCardStore()
    {
        var store = new Dictionary<long, UserSavedCard>();
        SavedCardRepo.Setup(r => r.GetByUserAsync(It.IsAny<long>()))
            .ReturnsAsync((long id) => store.TryGetValue(id, out var c) ? c : null);
        SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .ReturnsAsync((UserSavedCard c) =>
            {
                if (c.UpdatedAt == default)
                    c.UpdatedAt = Time.UtcNow;
                if (store.TryGetValue(c.UserId, out var existing))
                    c.CreatedAt = existing.CreatedAt;
                return store[c.UserId] = c;
            });
        SavedCardRepo.Setup(r => r.DeleteByUserAsync(It.IsAny<long>())).ReturnsAsync((long id) => store.Remove(id));
        SavedCardRepo.Setup(r => r.DeleteByUserIfNotUpdatedAfterAsync(It.IsAny<long>(), It.IsAny<DateTime>()))
            .ReturnsAsync((long id, DateTime limit) => store.TryGetValue(id, out var c) && c.UpdatedAt <= limit && store.Remove(id));
        return store;
    }

    /// <summary>
    /// Feature 034 (research R10): GET subscriptions/{id} no Asaas devolve a assinatura com o cliente (cus_...), usado na
    /// troca do cartao da assinatura.
    /// </summary>
    public void WithRemoteSubscription(string customer = "cus_1", string gatewayId = "sub_1") =>
        AsaasMock.Setup(a => a.GetSubscriptionAsync(gatewayId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo
            {
                Id = gatewayId, Customer = customer, Status = "ACTIVE", BillingType = AsaasBillingType.CREDIT_CARD
            });

    public static AsaasPaymentInfo Payment(string id = "pay_100", string status = AsaasPaymentStatus.CONFIRMED, decimal value = 24.75m,
        string billingType = AsaasBillingType.PIX, string? subscription = null, string dueDate = "2026-12-08") => new()
    {
        Id = id,
        Status = status,
        Value = value,
        BillingType = billingType,
        Subscription = subscription,
        DueDate = dueDate
    };

    public static PaymentInfo Pix(string? cpf = ValidCpf) => new() { Method = PaymentEnumNames.Pix, CpfCnpj = cpf };

    public static PaymentInfo Boleto(string? cpf = ValidCpf) => new() { Method = PaymentEnumNames.Boleto, CpfCnpj = cpf };

    public static PaymentInfo Card(string? cpf = ValidCpf) => new()
    {
        Method = PaymentEnumNames.CreditCard,
        CpfCnpj = cpf,
        CreditCard = TestCard(),
        CreditCardHolder = TestHolder()
    };

    /// <summary>Cartao de teste do Asaas (contracts/api.md).</summary>
    public static CreditCardInfo TestCard() => new()
    {
        HolderName = "NOME IMPRESSO",
        Number = "5162306219378829",
        ExpiryMonth = "05",
        ExpiryYear = "2028",
        Ccv = "318"
    };

    public static CreditCardHolderInfo TestHolder() => new()
    {
        Name = "Nome do titular",
        Email = "titular@exemplo.com",
        CpfCnpj = ValidCpf,
        PostalCode = "01310100",
        AddressNumber = "1000",
        Phone = "11999999999"
    };

    public static readonly JsonSerializerOptions SnapshotJson = new()
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        WriteIndented = false
    };
}

/// <summary>Linhas de log capturadas: mensagem formatada, valores dos parametros e excecao.</summary>
public sealed class LogSink
{
    public ConcurrentQueue<(LogLevel Level, string Text)> Entries { get; } = new();

    public string All => string.Join("\n", Entries.Select(e => e.Text));
}

public sealed class ListLogger<T> : ILogger<T>
{
    private readonly LogSink _sink;

    public ListLogger(LogSink sink) => _sink = sink;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var text = new StringBuilder(formatter(state, exception));
        if (state is IEnumerable<KeyValuePair<string, object?>> values)
            foreach (var kv in values)
                text.Append(" | ").Append(kv.Key).Append('=').Append(kv.Value);
        if (exception != null)
            text.Append(" | ").Append(exception);
        _sink.Entries.Enqueue((logLevel, text.ToString()));
    }
}

/// <summary>HttpMessageHandler falso: grava cada requisicao (com o corpo lido) e responde pela funcao dada.</summary>
public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string?, HttpResponseMessage> _respond;

    public FakeHttpHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) => _respond = respond;

    public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = new();

    public (HttpRequestMessage Request, string? Body) Last => Requests[^1];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request, body));
        return _respond(request, body);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Ok(string json) => Json(HttpStatusCode.OK, json);
}

/// <summary>
/// Compras em memoria. DbStatus e Applied fazem o papel do banco nos UPDATEs atomicos (TryUpdateStatusAsync e
/// TryMarkAppliedAsync); Snapshots guarda o JSON de cada gravacao.
/// </summary>
public sealed class FakePurchaseRepository : IAgentPurchaseRepository<AgentPurchase>
{
    private long _nextId = 100;

    public List<AgentPurchase> Items { get; } = new();
    public Dictionary<long, PurchasePaymentStatus> DbStatus { get; } = new();
    public HashSet<long> Applied { get; } = new();
    public List<string> Snapshots { get; } = new();
    public int UpdateCount { get; private set; }

    public AgentPurchase Seed(AgentPurchase purchase)
    {
        if (purchase.AgentPurchaseId == 0)
            purchase.AgentPurchaseId = _nextId++;
        Items.Add(purchase);
        DbStatus[purchase.AgentPurchaseId] = purchase.PaymentStatus;
        if (purchase.AppliedAt != null)
            Applied.Add(purchase.AgentPurchaseId);
        return purchase;
    }

    private PurchasePaymentStatus StatusOf(AgentPurchase p) => DbStatus.TryGetValue(p.AgentPurchaseId, out var s) ? s : p.PaymentStatus;

    private void Snapshot(AgentPurchase p) => Snapshots.Add(JsonSerializer.Serialize(p, PaymentTestContext.SnapshotJson));

    public Task<AgentPurchase> AddAsync(AgentPurchase purchase)
    {
        Seed(purchase);
        Snapshot(purchase);
        return Task.FromResult(purchase);
    }

    public Task<(List<AgentPurchase> Items, int Total)> ListByAgentAsync(long agentId, int page, int pageSize)
    {
        var all = Items.Where(p => p.AgentId == agentId).OrderByDescending(p => p.CreatedAt).ToList();
        return Task.FromResult((all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), all.Count));
    }

    public Task<(List<AgentPurchase> Items, int Total)> ListByAgentsAsync(IReadOnlyCollection<long> agentIds, int page, int pageSize)
    {
        var all = Items.Where(p => agentIds.Contains(p.AgentId)).OrderByDescending(p => p.CreatedAt).ToList();
        return Task.FromResult((all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), all.Count));
    }

    public Task<AgentPurchase?> GetByIdAsync(long agentPurchaseId) =>
        Task.FromResult(Items.FirstOrDefault(p => p.AgentPurchaseId == agentPurchaseId));

    public Task<AgentPurchase?> GetByGatewayPaymentIdAsync(string gatewayPaymentId) =>
        Task.FromResult(Items.FirstOrDefault(p => p.GatewayPaymentId == gatewayPaymentId));

    public Task<AgentPurchase> UpdateAsync(AgentPurchase purchase)
    {
        UpdateCount++;
        DbStatus[purchase.AgentPurchaseId] = purchase.PaymentStatus;
        Snapshot(purchase);
        return Task.FromResult(purchase);
    }

    public Task<List<AgentPurchase>> ListPendingAsync(DateTime olderThan, int limit) =>
        Task.FromResult(Items
            .Where(p => StatusOf(p) == PurchasePaymentStatus.Pending && !string.IsNullOrWhiteSpace(p.GatewayPaymentId) && p.CreatedAt < olderThan)
            .OrderBy(p => p.CreatedAt).Take(limit).ToList());

    public Task<AgentPurchase?> GetPendingTokenPackAsync(long agentId, long tokens) =>
        Task.FromResult(Items
            .Where(p => p.AgentId == agentId && p.Type == PurchaseType.TokenPack && p.Tokens == tokens && StatusOf(p) == PurchasePaymentStatus.Pending)
            .OrderByDescending(p => p.CreatedAt).FirstOrDefault());

    public Task<List<AgentPurchase>> ListBySubscriptionAsync(long agentSubscriptionId) =>
        Task.FromResult(Items.Where(p => p.AgentSubscriptionId == agentSubscriptionId)
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.AgentPurchaseId).ToList());

    public Task<bool> TryMarkAppliedAsync(long agentPurchaseId, DateTime appliedAt) => Task.FromResult(Applied.Add(agentPurchaseId));

    public Task<bool> TryUpdateStatusAsync(long agentPurchaseId, PurchasePaymentStatus from, PurchasePaymentStatus to, DateTime checkedAt)
    {
        if (!DbStatus.TryGetValue(agentPurchaseId, out var current) || current != from)
            return Task.FromResult(false);
        DbStatus[agentPurchaseId] = to;
        return Task.FromResult(true);
    }

    // ---------- Feature 035 ----------

    public Task DeferApplyAsync(long agentPurchaseId, DateTime applyAt)
    {
        Applied.Remove(agentPurchaseId);
        var purchase = Items.FirstOrDefault(p => p.AgentPurchaseId == agentPurchaseId);
        if (purchase != null)
        {
            purchase.AppliedAt = null;
            purchase.ApplyAt = applyAt;
        }
        return Task.CompletedTask;
    }

    private bool AwaitingApply(AgentPurchase p) =>
        p.ApplyAt != null && !Applied.Contains(p.AgentPurchaseId) && StatusOf(p) == PurchasePaymentStatus.Paid;

    public Task<List<AgentPurchase>> ListDueScheduledAsync(DateTime nowUtc, int limit) =>
        Task.FromResult(Items.Where(p => AwaitingApply(p) && p.ApplyAt <= nowUtc)
            .OrderBy(p => p.ApplyAt).ThenBy(p => p.AgentPurchaseId).Take(limit).ToList());

    public Task<List<AgentPurchase>> ListAwaitingApplyByAgentAsync(long agentId) =>
        Task.FromResult(Items.Where(p => p.AgentId == agentId && AwaitingApply(p))
            .OrderBy(p => p.ApplyAt).ThenBy(p => p.AgentPurchaseId).ToList());

    public Task<AgentPurchase?> GetLastAppliedPlanPurchaseAsync(long agentId) =>
        Task.FromResult(Items
            .Where(p => p.AgentId == agentId && p.Type != PurchaseType.TokenPack && Applied.Contains(p.AgentPurchaseId)
                && StatusOf(p) == PurchasePaymentStatus.Paid && p.Amount > 0)
            .OrderByDescending(p => p.AppliedAt).ThenByDescending(p => p.AgentPurchaseId)
            .FirstOrDefault());
}

/// <summary>
/// Lotes de tokens em memoria (feature 033), com a mesma idempotencia do indice unico (compra + inicio) e as mesmas
/// regras de validade do repositorio real. BaseAvailable soma um saldo ja existente (lotes de antes do teste).
/// </summary>
public sealed class FakeTokenLotRepository : IAgentTokenLotRepository<AgentTokenLot>
{
    private long _nextId = 500;

    public List<AgentTokenLot> Items { get; } = new();
    public Func<long> BaseAvailable { get; set; } = () => 0;

    public Task<int> AddRangeAsync(IReadOnlyCollection<AgentTokenLot> lots)
    {
        var inserted = 0;
        foreach (var lot in lots)
        {
            if (lot.AgentPurchaseId != null && Items.Any(l => l.AgentPurchaseId == lot.AgentPurchaseId && l.StartsAt == lot.StartsAt))
                continue;
            lot.LotId = _nextId++;
            Items.Add(lot);
            inserted++;
        }
        return Task.FromResult(inserted);
    }

    public Task<TokenLotAvailability> GetAvailableAsync(long agentId, DateTime nowUtc)
    {
        var active = Items.Where(l => l.AgentId == agentId && l.IsActive(nowUtc)).OrderBy(l => l.ExpiresAt).ThenBy(l => l.Source).ToList();
        var next = Items.Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan && l.IsScheduled(nowUtc))
            .OrderBy(l => l.StartsAt).FirstOrDefault();
        var first = active.FirstOrDefault();
        return Task.FromResult(new TokenLotAvailability(
            active.Where(l => l.Source == TokenLotSource.Plan).Sum(l => l.Unused),
            BaseAvailable() + active.Where(l => l.Source == TokenLotSource.Purchase).Sum(l => l.Unused),
            first?.ExpiresAt,
            first == null ? 0 : active.Where(l => l.ExpiresAt == first.ExpiresAt).Sum(l => l.Unused),
            next?.StartsAt,
            next?.TokensGranted ?? 0));
    }

    public Task<bool> HasAvailableAsync(long agentId, DateTime nowUtc) =>
        Task.FromResult(BaseAvailable() > 0 || Items.Any(l => l.AgentId == agentId && l.IsActive(nowUtc)));

    public Task<long> DebitAsync(long agentId, long tokens, DateTime nowUtc)
    {
        var remaining = tokens;
        foreach (var lot in Items.Where(l => l.AgentId == agentId && l.IsActive(nowUtc))
                     .OrderBy(l => l.ExpiresAt).ThenBy(l => l.Source).ThenBy(l => l.LotId))
        {
            var take = Math.Min(remaining, lot.Unused);
            lot.TokensUsed += take;
            remaining -= take;
            if (remaining <= 0)
                break;
        }
        return Task.FromResult(Math.Max(0, remaining));
    }

    public Task<(List<AgentTokenLot> Items, int Total)> ListAsync(long agentId, DateTime nowUtc, int page, int pageSize)
    {
        var all = Items.Where(l => l.AgentId == agentId && l.StartsAt <= (l.RevokedAt ?? nowUtc))
            .OrderByDescending(l => l.StartsAt).ThenByDescending(l => l.LotId).ToList();
        return Task.FromResult((all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), all.Count));
    }

    public Task<int> RevokeByPurchaseAsync(long agentPurchaseId, TokenLotRevokeReason reason, DateTime nowUtc) =>
        Task.FromResult(Revoke(Items.Where(l => l.AgentPurchaseId == agentPurchaseId), reason, nowUtc));

    public Task<int> RevokePlanLotsAsync(long agentId, TokenLotRevokeReason reason, DateTime nowUtc) =>
        Task.FromResult(Revoke(Items.Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan), reason, nowUtc));

    // ---------- Feature 035 ----------

    public Task<AgentTokenLot?> GetCurrentPlanLotAsync(long agentId, DateTime nowUtc) =>
        Task.FromResult(Items
            .Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan && l.RevokedAt == null && l.AgentPurchaseId != null
                && l.StartsAt <= nowUtc && l.ExpiresAt > nowUtc)
            .OrderByDescending(l => l.StartsAt).ThenByDescending(l => l.LotId)
            .FirstOrDefault());

    public Task<List<AgentTokenLot>> ListScheduledPlanLotsAsync(long agentId, DateTime nowUtc) =>
        Task.FromResult(Items
            .Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan && l.RevokedAt == null && l.AgentPurchaseId != null
                && l.StartsAt > nowUtc)
            .OrderBy(l => l.StartsAt).ToList());

    public Task<List<AgentTokenLot>> ListPlanLotsByPurchaseAsync(long agentPurchaseId) =>
        Task.FromResult(Items.Where(l => l.AgentPurchaseId == agentPurchaseId && l.Source == TokenLotSource.Plan)
            .OrderBy(l => l.StartsAt).ToList());

    private static int Revoke(IEnumerable<AgentTokenLot> lots, TokenLotRevokeReason reason, DateTime nowUtc)
    {
        var count = 0;
        foreach (var lot in lots.Where(l => l.RevokedAt == null && l.ExpiresAt > nowUtc).ToList())
        {
            lot.RevokedAt = nowUtc;
            lot.RevokeReason = reason;
            count++;
        }
        return count;
    }
}

/// <summary>Assinaturas em memoria; Snapshots guarda o JSON de cada gravacao.</summary>
public sealed class FakeSubscriptionRepository : IAgentSubscriptionRepository<AgentSubscription>
{
    private long _nextId = 90;

    public List<AgentSubscription> Items { get; } = new();
    public List<string> Snapshots { get; } = new();
    public List<long> AgentIdsWithoutSubscription { get; } = new();

    public AgentSubscription Seed(AgentSubscription subscription)
    {
        if (subscription.AgentSubscriptionId == 0)
            subscription.AgentSubscriptionId = _nextId++;
        Items.Add(subscription);
        return subscription;
    }

    private void Snapshot(AgentSubscription s) => Snapshots.Add(JsonSerializer.Serialize(s, PaymentTestContext.SnapshotJson));

    public Task<AgentSubscription?> GetByIdAsync(long agentSubscriptionId) =>
        Task.FromResult(Items.FirstOrDefault(s => s.AgentSubscriptionId == agentSubscriptionId));

    public Task<AgentSubscription?> GetActiveByAgentAsync(long agentId) =>
        Task.FromResult(Items.FirstOrDefault(s => s.AgentId == agentId
            && s.Status is AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue));

    public Task<AgentSubscription?> GetPendingByAgentAsync(long agentId) =>
        Task.FromResult(Items.Where(s => s.AgentId == agentId && s.Status == AgentSubscriptionStatus.Pending)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.AgentSubscriptionId).FirstOrDefault());

    public Task<AgentSubscription?> GetByGatewayIdAsync(string gatewaySubscriptionId) =>
        Task.FromResult(Items.FirstOrDefault(s => s.GatewaySubscriptionId == gatewaySubscriptionId));

    public Task<AgentSubscription> AddAsync(AgentSubscription subscription)
    {
        Seed(subscription);
        Snapshot(subscription);
        return Task.FromResult(subscription);
    }

    public Task<AgentSubscription> UpdateAsync(AgentSubscription subscription)
    {
        Snapshot(subscription);
        return Task.FromResult(subscription);
    }

    public Task<List<AgentSubscription>> ListOverdueAsync(DateOnly today) =>
        Task.FromResult(Items.Where(s => s.Status == AgentSubscriptionStatus.Overdue && s.OverdueSince <= today).ToList());

    public Task<List<AgentSubscription>> ListCanceledEndingAsync(DateTime now) =>
        Task.FromResult(Items.Where(s => s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null && s.EndsAt <= now).ToList());

    public Task<List<AgentSubscription>> ListByAgentAsync(long agentId) =>
        Task.FromResult(Items.Where(s => s.AgentId == agentId)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.AgentSubscriptionId).ToList());

    public Task<List<AgentSubscription>> ListCurrentAsync() =>
        Task.FromResult(Items.Where(s => s.Status is AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue
            && !string.IsNullOrWhiteSpace(s.GatewaySubscriptionId)).ToList());

    public Task<List<long>> ListAgentIdsWithoutSubscriptionAsync(string freePlanKey, DateTime renewsBefore) =>
        Task.FromResult(AgentIdsWithoutSubscription.ToList());
}
