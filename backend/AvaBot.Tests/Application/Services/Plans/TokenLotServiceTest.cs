using Microsoft.Extensions.Options;
using Moq;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.Application.Services;
using AvaBot.Tests.Application.Services.Payments;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>
/// Feature 033 (T036, research R5, data-model.md): lotes de tokens com validade. Compra de pacote valida 720 h, um lote
/// por periodo do plano (12 no anual, nenhum sem tokens), substituicao no upgrade, revogacoes nos estornos, situacao
/// derivada e a soma Recebidos = Usados + Restantes + Expirados + Retirados. Repositorio em memoria
/// (FakeTokenLotRepository, com a idempotencia do indice unico compra + inicio).
/// </summary>
public class TokenLotServiceTest
{
    private const long AgentId = 12;
    private const long OwnerId = 7;

    /// <summary>2026-12-09 15:00 UTC = 12:00 em Brasilia.</summary>
    private static readonly DateTime Now = new(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc);

    private readonly FakeTokenLotRepository _repo = new();
    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly FixedTimeProvider _time = new() { Now = new DateTimeOffset(Now) };
    private readonly PaymentsSettings _settings = new();
    private readonly LogSink _logs = new();
    private readonly Agent _agent = new() { AgentId = AgentId, OwnerUserId = OwnerId, Name = "Loja", Slug = "loja", PlanKey = PlanKeys.Free };
    private readonly TokenLotService _sut;

    private static readonly PlansSettings Catalog = PlansSettings.CreateDefault();

    public TokenLotServiceTest()
    {
        _agents.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(_agent);
        _sut = new TokenLotService(_repo, _agents.Object, Options.Create(_settings), _time, new ListLogger<TokenLotService>(_logs));
    }

    private static DateTime Midnight(int year, int month, int day) => new DateTime(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    private static AgentPurchase Purchase(long id, PurchaseType type = PurchaseType.TokenPack, long? tokens = 5_000_000) => new()
    {
        AgentPurchaseId = id,
        AgentId = AgentId,
        Type = type,
        Tokens = tokens,
        CreatedAt = Now.AddMinutes(-5)
    };

    private AgentTokenLot Lot(TokenLotSource source, long granted, long used = 0, DateTime? startsAt = null, DateTime? expiresAt = null,
        DateTime? revokedAt = null, TokenLotRevokeReason? reason = null, long? purchaseId = null)
    {
        var lot = new AgentTokenLot
        {
            AgentId = AgentId,
            Source = source,
            AgentPurchaseId = purchaseId,
            PlanKey = source == TokenLotSource.Plan ? PlanKeys.Pro : null,
            PlanName = source == TokenLotSource.Plan ? "Pro" : null,
            TokensGranted = granted,
            TokensUsed = used,
            StartsAt = startsAt ?? Now.AddDays(-5),
            ExpiresAt = expiresAt ?? Now.AddDays(25),
            RevokedAt = revokedAt,
            RevokeReason = reason,
            CreatedAt = (startsAt ?? Now.AddDays(-5))
        };
        _repo.AddRangeAsync(new[] { lot }).GetAwaiter().GetResult();
        return lot;
    }

    // ---------- Compra de pacote ----------

    [Fact]
    public async Task CreatePurchaseLot_ShouldBeValidFor720Hours_FromTheConfirmation()
    {
        var lot = await _sut.CreatePurchaseLotAsync(Purchase(300), Now);

        Assert.NotNull(lot);
        var stored = Assert.Single(_repo.Items);
        Assert.Same(lot, stored);
        Assert.Equal(TokenLotSource.Purchase, stored.Source);
        Assert.Equal(300, stored.AgentPurchaseId);
        Assert.Equal(AgentId, stored.AgentId);
        Assert.Equal(5_000_000, stored.TokensGranted);
        Assert.Equal(0, stored.TokensUsed);
        Assert.Equal(Now, stored.StartsAt);
        Assert.Equal(Now.AddHours(720), stored.ExpiresAt);
        Assert.Equal(new DateTime(2027, 1, 8, 15, 0, 0, DateTimeKind.Utc), stored.ExpiresAt);
        Assert.Null(stored.PlanKey);
        Assert.Null(stored.RevokedAt);
    }

    [Fact]
    public async Task CreatePurchaseLot_ShouldFollowTheConfiguredValidity()
    {
        _settings.PurchasedTokenValidityHours = 48;

        var lot = await _sut.CreatePurchaseLotAsync(Purchase(300), Now);

        Assert.Equal(Now.AddHours(48), lot!.ExpiresAt);
    }

    [Fact]
    public async Task CreatePurchaseLot_ShouldNotDuplicate_WhenTheSameConfirmationIsAppliedTwice()
    {
        await _sut.CreatePurchaseLotAsync(Purchase(300), Now);
        await _sut.CreatePurchaseLotAsync(Purchase(300), Now);

        Assert.Single(_repo.Items);
        Assert.Contains(_logs.Entries, e => e.Text.Contains("ja existia"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task CreatePurchaseLot_ShouldRefuse_WithoutTokens(long? tokens)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreatePurchaseLotAsync(Purchase(300, tokens: tokens), Now));

        Assert.Empty(_repo.Items);
    }

    // ---------- Lotes do plano ----------

    [Fact]
    public async Task CreatePlanLots_Monthly_ShouldCreateOneLot_WithThePlanQuota()
    {
        var plan = Catalog.Find(PlanKeys.Business)!;
        var period = _sut.ComputePeriod(_agent, BillingCycle.Monthly, isReplacement: true, Now);

        var created = await _sut.CreatePlanLotsAsync(_agent, Purchase(400, PurchaseType.Upgrade, null), plan, period, Now);

        Assert.Equal(1, created);
        var lot = Assert.Single(_repo.Items);
        Assert.Equal(TokenLotSource.Plan, lot.Source);
        Assert.Equal(400, lot.AgentPurchaseId);
        Assert.Equal(PlanKeys.Business, lot.PlanKey);
        Assert.Equal("Business", lot.PlanName);
        Assert.Equal(3_000_000, lot.TokensGranted);
        Assert.Equal(Midnight(2026, 12, 9), lot.StartsAt);
        Assert.Equal(Midnight(2027, 1, 9), lot.ExpiresAt);
        Assert.Equal(Now, lot.CreatedAt);
    }

    [Fact]
    public async Task CreatePlanLots_Annual_ShouldCreateTwelveConsecutiveLots()
    {
        var plan = Catalog.Find(PlanKeys.Pro)!;
        var period = _sut.ComputePeriod(_agent, BillingCycle.Annual, isReplacement: true, Now);

        var created = await _sut.CreatePlanLotsAsync(_agent, Purchase(400, PurchaseType.Upgrade, null), plan, period, Now);

        Assert.Equal(12, created);
        var lots = _repo.Items.OrderBy(l => l.StartsAt).ToList();
        Assert.Equal(12, lots.Count);
        Assert.All(lots, l => Assert.Equal(1_000_000, l.TokensGranted));
        Assert.All(lots, l => Assert.Equal(400, l.AgentPurchaseId));
        Assert.Equal(Midnight(2026, 12, 9), lots[0].StartsAt);
        Assert.Equal(Midnight(2027, 1, 9), lots[0].ExpiresAt);
        Assert.Equal(Midnight(2027, 12, 5), lots[^1].ExpiresAt);
        for (var k = 1; k < lots.Count; k++)
            Assert.Equal(lots[k - 1].ExpiresAt, lots[k].StartsAt);
        // So o primeiro esta liberado; os demais ficam "a liberar" e nao contam no saldo.
        Assert.Equal(1_000_000, await _sut.GetAvailableTokensAsync(AgentId, Now));
        Assert.Equal(11, lots.Count(l => l.StatusAt(Now) == TokenLotEnumNames.Scheduled));
    }

    [Fact]
    public async Task CreatePlanLots_Annual_ShouldBeIdempotent_ForTheSamePurchase()
    {
        var plan = Catalog.Find(PlanKeys.Pro)!;
        var period = _sut.ComputePeriod(_agent, BillingCycle.Annual, isReplacement: true, Now);
        var purchase = Purchase(400, PurchaseType.Upgrade, null);

        await _sut.CreatePlanLotsAsync(_agent, purchase, plan, period, Now);
        var second = await _sut.CreatePlanLotsAsync(_agent, purchase, plan, period, Now);

        Assert.Equal(0, second);
        Assert.Equal(12, _repo.Items.Count);
    }

    [Theory]
    [InlineData(PlanKeys.Basic)]
    [InlineData(PlanKeys.Free)]
    public async Task CreatePlanLots_ShouldCreateNothing_ForAPlanWithoutTokens(string planKey)
    {
        var period = _sut.ComputePeriod(_agent, BillingCycle.Annual, isReplacement: true, Now);

        var created = await _sut.CreatePlanLotsAsync(_agent, Purchase(400, PurchaseType.Upgrade, null), Catalog.Find(planKey)!, period, Now);

        Assert.Equal(0, created);
        Assert.Empty(_repo.Items);
    }

    [Fact]
    public async Task CreatePlanLots_ShouldWork_WithoutAPurchase()
    {
        var period = _sut.ComputePeriod(_agent, BillingCycle.Monthly, isReplacement: true, Now);

        await _sut.CreatePlanLotsAsync(_agent, null, Catalog.Find(PlanKeys.Pro)!, period, Now);

        Assert.Null(Assert.Single(_repo.Items).AgentPurchaseId);
    }

    [Fact]
    public async Task CreatePlanLots_ShouldStartTheRenewalLot_WhenTheCurrentOneExpires()
    {
        // Pro vencendo em 08/01 (cobertura ate 09/01 00:00), renovado em dia hoje.
        _agent.PlanKey = PlanKeys.Pro;
        _agent.PlanRenewsAt = Midnight(2027, 1, 9);
        var current = Lot(TokenLotSource.Plan, 1_000_000, startsAt: Midnight(2026, 12, 10), expiresAt: Midnight(2027, 1, 9), purchaseId: 399);
        var period = _sut.ComputePeriod(_agent, BillingCycle.Monthly, isReplacement: false, Now);

        await _sut.CreatePlanLotsAsync(_agent, Purchase(400, PurchaseType.Renewal, null), Catalog.Find(PlanKeys.Pro)!, period, Now);

        var renewal = _repo.Items.Single(l => l.AgentPurchaseId == 400);
        Assert.Equal(current.ExpiresAt, renewal.StartsAt);
        Assert.Equal(Midnight(2027, 2, 8), renewal.ExpiresAt);
        Assert.Equal(TokenLotEnumNames.Scheduled, renewal.StatusAt(Now));
        Assert.Null(current.RevokedAt);
    }

    // ---------- ComputePeriod ----------

    [Fact]
    public void ComputePeriod_ShouldIgnoreTheDatesOfTheFreePlan()
    {
        _agent.PlanKey = PlanKeys.Free;
        _agent.PlanRenewsAt = Now.AddDays(20);

        var period = _sut.ComputePeriod(_agent, BillingCycle.Monthly, isReplacement: false, Now);

        Assert.Equal(Midnight(2026, 12, 9), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 1, 8), period.DueDate);
    }

    [Fact]
    public void ComputePeriod_ShouldGlueToTheCurrentCoverage_OnAPaidPlan()
    {
        _agent.PlanKey = PlanKeys.Business;
        _agent.PlanRenewsAt = Midnight(2026, 12, 20);

        var period = _sut.ComputePeriod(_agent, BillingCycle.Monthly, isReplacement: false, Now);

        Assert.Equal(Midnight(2026, 12, 19), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 1, 18), period.DueDate);
        Assert.Same(_settings, _sut.Settings);
    }

    // ---------- Substituicao (upgrade) ----------

    [Fact]
    public async Task ReplacePlanLots_ShouldRevokeActiveAndScheduledPlanLots_Only()
    {
        var active = Lot(TokenLotSource.Plan, 1_000_000, used: 400_000);
        var scheduled = Lot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddDays(25), expiresAt: Now.AddDays(55));
        var expired = Lot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddDays(-40), expiresAt: Now.AddDays(-10));
        var bought = Lot(TokenLotSource.Purchase, 5_000_000);

        var revoked = await _sut.ReplacePlanLotsAsync(AgentId, Now);

        Assert.Equal(2, revoked);
        Assert.Equal(TokenLotRevokeReason.Replaced, active.RevokeReason);
        Assert.Equal(Now, active.RevokedAt);
        Assert.Equal(TokenLotRevokeReason.Replaced, scheduled.RevokeReason);
        Assert.Null(expired.RevokedAt);
        Assert.Null(bought.RevokedAt);
        Assert.Equal(400_000, active.TokensUsed);
        Assert.Equal(5_000_000, await _sut.GetAvailableTokensAsync(AgentId, Now));
    }

    [Fact]
    public async Task Upgrade_ShouldReplaceTheOldPlanLots_AndCreateTheNewOnes()
    {
        _agent.PlanKey = PlanKeys.Pro;
        _agent.PlanRenewsAt = Midnight(2026, 12, 25);
        var old = Lot(TokenLotSource.Plan, 1_000_000, used: 100_000, startsAt: Midnight(2026, 11, 25), expiresAt: Midnight(2026, 12, 25), purchaseId: 10);
        var period = _sut.ComputePeriod(_agent, BillingCycle.Monthly, isReplacement: true, Now);

        await _sut.ReplacePlanLotsAsync(AgentId, Now);
        await _sut.CreatePlanLotsAsync(_agent, Purchase(400, PurchaseType.Upgrade, null), Catalog.Find(PlanKeys.Max)!, period, Now);

        Assert.Equal(TokenLotEnumNames.Replaced, old.StatusAt(Now));
        var created = _repo.Items.Single(l => l.AgentPurchaseId == 400);
        Assert.Equal(Midnight(2026, 12, 9), created.StartsAt);
        Assert.Equal(10_000_000, await _sut.GetAvailableTokensAsync(AgentId, Now));
    }

    // ---------- Estornos ----------

    [Fact]
    public async Task RevokeForRefund_OfATokenPack_ShouldRevokeOnlyThatLot_WithRefund()
    {
        var pack = Lot(TokenLotSource.Purchase, 5_000_000, used: 1_000_000, purchaseId: 300);
        var otherPack = Lot(TokenLotSource.Purchase, 1_000_000, purchaseId: 301);
        var plan = Lot(TokenLotSource.Plan, 1_000_000, purchaseId: 302);

        var revoked = await _sut.RevokeForRefundAsync(Purchase(300), Now);

        Assert.Equal(1, revoked);
        Assert.Equal(TokenLotRevokeReason.Refund, pack.RevokeReason);
        Assert.Equal(TokenLotEnumNames.Refunded, pack.StatusAt(Now));
        Assert.Null(otherPack.RevokedAt);
        Assert.Null(plan.RevokedAt);
        Assert.Contains(_logs.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task RevokeForRefund_OfAPlanPayment_ShouldRevokeItsActiveAndScheduledLots_WithPlanRefund()
    {
        var active = Lot(TokenLotSource.Plan, 1_000_000, purchaseId: 400);
        var scheduled = Lot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddDays(25), expiresAt: Now.AddDays(55), purchaseId: 400);
        var expired = Lot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddDays(-60), expiresAt: Now.AddDays(-30), purchaseId: 400);
        var otherPayment = Lot(TokenLotSource.Plan, 1_000_000, purchaseId: 401);

        var revoked = await _sut.RevokeForRefundAsync(Purchase(400, PurchaseType.Upgrade, null), Now);

        Assert.Equal(2, revoked);
        Assert.Equal(TokenLotRevokeReason.PlanRefund, active.RevokeReason);
        Assert.Equal(TokenLotRevokeReason.PlanRefund, scheduled.RevokeReason);
        Assert.Equal(TokenLotEnumNames.Refunded, active.StatusAt(Now));
        Assert.Null(expired.RevokedAt);
        Assert.Null(otherPayment.RevokedAt);
    }

    [Theory]
    [InlineData(PurchaseType.Upgrade)]
    [InlineData(PurchaseType.Renewal)]
    [InlineData(PurchaseType.Downgrade)]
    public async Task RevokeForRefund_ShouldUsePlanRefund_ForEveryPlanPurchaseType(PurchaseType type)
    {
        var lot = Lot(TokenLotSource.Plan, 1_000_000, purchaseId: 400);

        await _sut.RevokeForRefundAsync(Purchase(400, type, null), Now);

        Assert.Equal(TokenLotRevokeReason.PlanRefund, lot.RevokeReason);
    }

    // ---------- Situacao derivada (data-model.md) ----------

    public static TheoryData<long, long, int, int, int?, TokenLotRevokeReason?, string, long, long, long> Situations() => new()
    {
        // recebidos, usados, inicio (dias), fim (dias), revogado (dias), motivo, situacao, restantes, expirados, retirados
        { 1_000_000, 300_000, -5, 25, null, null, TokenLotEnumNames.Active, 700_000, 0, 0 },
        { 1_000_000, 0, 0, 30, null, null, TokenLotEnumNames.Active, 1_000_000, 0, 0 },
        { 1_000_000, 1_000_000, -5, 25, null, null, TokenLotEnumNames.Exhausted, 0, 0, 0 },
        { 1_000_000, 1_000_000, -40, -10, null, null, TokenLotEnumNames.Exhausted, 0, 0, 0 },
        { 1_000_000, 250_000, -40, -10, null, null, TokenLotEnumNames.Expired, 0, 750_000, 0 },
        { 1_000_000, 0, -30, 0, null, null, TokenLotEnumNames.Expired, 0, 1_000_000, 0 },
        { 1_000_000, 0, 5, 35, null, null, TokenLotEnumNames.Scheduled, 1_000_000, 0, 0 },
        { 5_000_000, 2_000_000, -5, 25, -1, TokenLotRevokeReason.Refund, TokenLotEnumNames.Refunded, 0, 0, 3_000_000 },
        { 1_000_000, 100_000, -5, 25, -1, TokenLotRevokeReason.PlanRefund, TokenLotEnumNames.Refunded, 0, 0, 900_000 },
        { 1_000_000, 600_000, -5, 25, -1, TokenLotRevokeReason.Replaced, TokenLotEnumNames.Replaced, 0, 0, 400_000 },
        { 1_000_000, 0, 5, 35, -1, TokenLotRevokeReason.Replaced, TokenLotEnumNames.Replaced, 0, 0, 1_000_000 },
        { 1_000_000, 100_000, -40, -10, -20, TokenLotRevokeReason.Refund, TokenLotEnumNames.Refunded, 0, 0, 900_000 }
    };

    [Theory]
    [MemberData(nameof(Situations))]
    public void ToInfo_ShouldDeriveTheSituation_AndBalanceTheColumns(long granted, long used, int startDays, int endDays,
        int? revokedDays, TokenLotRevokeReason? reason, string status, long remaining, long expired, long revoked)
    {
        var lot = new AgentTokenLot
        {
            LotId = 1,
            AgentId = AgentId,
            Source = TokenLotSource.Purchase,
            TokensGranted = granted,
            TokensUsed = used,
            StartsAt = Now.AddDays(startDays),
            ExpiresAt = Now.AddDays(endDays),
            RevokedAt = revokedDays is { } d ? Now.AddDays(d) : null,
            RevokeReason = reason
        };

        var info = TokenLotService.ToInfo(lot, Now);

        Assert.Equal(status, info.Status);
        Assert.Equal(used, info.TokensUsed);
        Assert.Equal(remaining, info.TokensRemaining);
        Assert.Equal(expired, info.TokensExpired);
        Assert.Equal(revoked, info.TokensRevoked);
        // Recebidos = Usados + Restantes + Expirados + Retirados.
        Assert.Equal(info.TokensGranted, info.TokensUsed + info.TokensRemaining + info.TokensExpired + info.TokensRevoked);
    }

    [Fact]
    public void ToInfo_ShouldCapTheUsedTokens_AndStillBalance()
    {
        var lot = new AgentTokenLot
        {
            Source = TokenLotSource.Plan, TokensGranted = 1_000, TokensUsed = 1_500, StartsAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(29)
        };

        var info = TokenLotService.ToInfo(lot, Now);

        Assert.Equal(1_000, info.TokensUsed);
        Assert.Equal(info.TokensGranted, info.TokensUsed + info.TokensRemaining + info.TokensExpired + info.TokensRevoked);
    }

    [Theory]
    [InlineData(7.0, true)]
    [InlineData(6.5, true)]
    [InlineData(0.01, true)]
    [InlineData(7.01, false)]
    [InlineData(20.0, false)]
    public void ToInfo_ShouldFlagExpiringSoon_WithinSevenDays(double daysLeft, bool expected)
    {
        var lot = new AgentTokenLot
        {
            Source = TokenLotSource.Purchase, TokensGranted = 1_000, StartsAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(daysLeft)
        };

        Assert.Equal(expected, TokenLotService.ToInfo(lot, Now).ExpiringSoon);
    }

    [Fact]
    public void ToInfo_ShouldNotFlagExpiringSoon_OnExhaustedOrRevokedLots()
    {
        var exhausted = new AgentTokenLot { TokensGranted = 1_000, TokensUsed = 1_000, StartsAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(1) };
        var revoked = new AgentTokenLot
        {
            TokensGranted = 1_000, StartsAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(1), RevokedAt = Now, RevokeReason = TokenLotRevokeReason.Refund
        };

        Assert.False(TokenLotService.ToInfo(exhausted, Now).ExpiringSoon);
        Assert.False(TokenLotService.ToInfo(revoked, Now).ExpiringSoon);
    }

    [Fact]
    public void ToInfo_ShouldShowThePlanNameOnlyForPlanLots()
    {
        var plan = new AgentTokenLot
        {
            LotId = 9, Source = TokenLotSource.Plan, PlanName = "Pro", TokensGranted = 1, StartsAt = Now, ExpiresAt = Now.AddDays(30), AgentPurchaseId = 4
        };
        var bought = new AgentTokenLot { Source = TokenLotSource.Purchase, PlanName = "Pro", TokensGranted = 1, StartsAt = Now, ExpiresAt = Now.AddDays(30) };

        var planInfo = TokenLotService.ToInfo(plan, Now);
        var boughtInfo = TokenLotService.ToInfo(bought, Now);

        Assert.Equal("plan", planInfo.Source);
        Assert.Equal("Pro", planInfo.PlanName);
        Assert.Equal(9, planInfo.LotId);
        Assert.Equal(4, planInfo.AgentPurchaseId);
        Assert.Equal(Now, planInfo.StartsAt);
        Assert.Equal(Now.AddDays(30), planInfo.ExpiresAt);
        Assert.Equal("purchase", boughtInfo.Source);
        Assert.Null(boughtInfo.PlanName);
    }

    [Fact]
    public async Task Totals_ShouldBalance_AfterPurchasesConsumptionExpirationAndRefund()
    {
        // Pacote A comprado ha 40 dias (vencido com sobra), pacote B estornado, plano ativo consumido em parte.
        var expired = Lot(TokenLotSource.Purchase, 1_000_000, used: 200_000, startsAt: Now.AddDays(-40), expiresAt: Now.AddDays(-10), purchaseId: 1);
        var refunded = Lot(TokenLotSource.Purchase, 5_000_000, used: 500_000, purchaseId: 2);
        var plan = Lot(TokenLotSource.Plan, 3_000_000, purchaseId: 3);
        await _sut.RevokeForRefundAsync(Purchase(2), Now);
        await _repo.DebitAsync(AgentId, 1_250_000, Now);

        var page = await _sut.ListAsync(AgentId, OwnerId, 1, 50);

        var granted = page.Items.Sum(i => i.TokensGranted);
        Assert.Equal(9_000_000, granted);
        Assert.Equal(granted, page.Items.Sum(i => i.TokensUsed + i.TokensRemaining + i.TokensExpired + i.TokensRevoked));
        Assert.Equal(1_250_000, plan.TokensUsed);
        Assert.Equal(800_000, page.Items.Single(i => i.LotId == expired.LotId).TokensExpired);
        Assert.Equal(4_500_000, page.Items.Single(i => i.LotId == refunded.LotId).TokensRevoked);
        Assert.Equal(1_750_000, page.Items.Single(i => i.LotId == plan.LotId).TokensRemaining);
    }

    // ---------- ListAsync ----------

    [Fact]
    public async Task List_ShouldRefuseANonMember_WithAgentNotFound()
    {
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.ListAsync(AgentId, 999, 1, 20));

        Assert.Equal("Agente nao encontrado", ex.Message);
    }

    [Fact]
    public async Task List_ShouldHideScheduledLots_AndOrderByTheMostRecentStart()
    {
        var older = Lot(TokenLotSource.Purchase, 1_000, startsAt: Now.AddDays(-20), expiresAt: Now.AddDays(10));
        var newer = Lot(TokenLotSource.Plan, 1_000, startsAt: Now.AddDays(-2), expiresAt: Now.AddDays(28));
        Lot(TokenLotSource.Plan, 1_000, startsAt: Now.AddDays(28), expiresAt: Now.AddDays(58));
        // Revogado antes de comecar (upgrade com o anual a liberar): tambem fica fora.
        Lot(TokenLotSource.Plan, 1_000, startsAt: Now.AddDays(58), expiresAt: Now.AddDays(88), revokedAt: Now.AddDays(-1),
            reason: TokenLotRevokeReason.Replaced);

        var page = await _sut.ListAsync(AgentId, OwnerId, 1, 20);

        Assert.Equal(2, page.Total);
        Assert.Equal(new[] { newer.LotId, older.LotId }, page.Items.Select(i => i.LotId));
        Assert.DoesNotContain(page.Items, i => i.Status == TokenLotEnumNames.Scheduled);
    }

    [Theory]
    [InlineData(0, 0, 1, TokenLotService.DefaultPageSize)]
    [InlineData(-3, 5, 1, 5)]
    [InlineData(2, 100, 2, TokenLotService.MaxPageSize)]
    [InlineData(1, 50, 1, 50)]
    public async Task List_ShouldNormalizeThePaging(int page, int pageSize, int expectedPage, int expectedPageSize)
    {
        var result = await _sut.ListAsync(AgentId, OwnerId, page, pageSize);

        Assert.Equal(expectedPage, result.Page);
        Assert.Equal(expectedPageSize, result.PageSize);
    }

    [Fact]
    public async Task List_ShouldPage()
    {
        for (var i = 0; i < 5; i++)
            Lot(TokenLotSource.Purchase, 1_000, startsAt: Now.AddDays(-i), expiresAt: Now.AddDays(30 - i));

        var second = await _sut.ListAsync(AgentId, OwnerId, 2, 2);

        Assert.Equal(5, second.Total);
        Assert.Equal(2, second.Items.Count);
        Assert.Equal(new[] { Now.AddDays(-2), Now.AddDays(-3) }, second.Items.Select(i => i.StartsAt));
    }
}
