using Xunit;
using Moq;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.Application.Services.Payments;
using Microsoft.Extensions.Logging.Abstractions;

namespace AvaBot.Tests.Application.Services.AiConfig;

/// <summary>
/// Feature 033: o saldo vem dos lotes com validade (a cota mensal e o saldo avulso sairam). A linha do mes fica so como
/// estatistica (consumo e mensagens bloqueadas). Os testes antigos de cota mensal/avulso foram adaptados a este modelo.
/// </summary>
public class TokenQuotaServiceTest
{
    private const long AgentId = 4;

    // 2026-12-07 15:00 UTC = 12:00 em Brasilia: mes de dezembro.
    private static readonly DateTime Now = new(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly December = new(2026, 12, 1);

    private readonly FakeTokenLotRepository _lots = new();
    private readonly Mock<IAgentTokenBalanceRepository<AgentTokenBalance>> _repoMock = new();
    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly Mock<IAgentFreezeService> _freezeMock = new();
    private readonly Agent _agent = new() { AgentId = AgentId, Name = "Ava", Slug = "ava", PlanKey = "pro" };
    private readonly TokenQuotaService _sut;

    public TokenQuotaServiceTest()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId)).ReturnsAsync(_agent);
        _freezeMock.Setup(f => f.GetAsync(It.IsAny<Agent>())).ReturnsAsync(AgentFreezeState.NotFrozen);
        _sut = CreateSut(_lots);
    }

    private TokenQuotaService CreateSut(IAgentTokenLotRepository<AgentTokenLot> lots) => new(
        lots,
        _repoMock.Object,
        _agentsMock.Object,
        AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(),
        _freezeMock.Object,
        NullLogger<TokenQuotaService>.Instance,
        () => Now);

    private AgentTokenLot AddLot(TokenLotSource source, long granted, long used = 0, DateTime? startsAt = null,
        DateTime? expiresAt = null, DateTime? revokedAt = null)
    {
        var lot = new AgentTokenLot
        {
            AgentId = AgentId,
            Source = source,
            TokensGranted = granted,
            TokensUsed = used,
            StartsAt = startsAt ?? Now.AddDays(-5),
            ExpiresAt = expiresAt ?? Now.AddDays(25),
            RevokedAt = revokedAt,
            CreatedAt = Now.AddDays(-5)
        };
        _lots.AddRangeAsync(new[] { lot }).GetAwaiter().GetResult();
        return lot;
    }

    private void ArrangeBalance(long used, int blocked = 0) =>
        _repoMock.Setup(r => r.GetAsync(AgentId, December)).ReturnsAsync(new AgentTokenBalance
        {
            AgentId = AgentId,
            PeriodStart = December,
            QuotaTokens = 0,
            UsedTokens = used,
            BlockedMessages = blocked
        });

    // ---------- Mes de estatistica (UTC-3) ----------

    [Theory]
    [InlineData("2026-12-01T02:00:00Z", "2026-11-01")] // 23:00 de 30/11 em Brasilia
    [InlineData("2026-12-01T02:59:59Z", "2026-11-01")]
    [InlineData("2026-12-01T03:00:00Z", "2026-12-01")] // meia-noite em Brasilia
    [InlineData("2026-12-31T23:59:59Z", "2026-12-01")]
    [InlineData("2027-01-01T01:00:00Z", "2026-12-01")] // virada de ano: ainda dezembro
    [InlineData("2027-01-01T03:00:00Z", "2027-01-01")]
    [InlineData("2026-03-01T00:00:00Z", "2026-02-01")] // fevereiro curto
    public void PeriodStartFor_ShouldUseBrasiliaTime(string utc, string expected)
    {
        var utcNow = DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal);

        Assert.Equal(DateOnly.Parse(expected), TokenQuotaService.PeriodStartFor(utcNow));
    }

    // ---------- EnsureAvailableAsync ----------

    [Fact]
    public async Task EnsureAvailableAsync_ShouldPass_WhenThereIsAValidLot()
    {
        AddLot(TokenLotSource.Plan, 1_000_000, used: 999_999);

        await _sut.EnsureAvailableAsync(AgentId);

        _repoMock.Verify(r => r.IncrementBlockedAsync(It.IsAny<long>(), It.IsAny<DateOnly>()), Times.Never);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldPass_WhenOnlyAPurchasedLotIsLeft()
    {
        AddLot(TokenLotSource.Plan, 1_000_000, used: 1_000_000);
        AddLot(TokenLotSource.Purchase, 5_000_000);

        await _sut.EnsureAvailableAsync(AgentId);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldThrowAndCountTheBlockedMessage_WhenThereIsNoValidLot()
    {
        AddLot(TokenLotSource.Plan, 1_000_000, used: 1_000_000);
        AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: Now.AddSeconds(-1));
        AddLot(TokenLotSource.Purchase, 5_000_000, revokedAt: Now.AddDays(-1));
        AddLot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddDays(1), expiresAt: Now.AddDays(31));

        await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));

        _repoMock.Verify(r => r.IncrementBlockedAsync(AgentId, December), Times.Once);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldStillThrowQuotaExceeded_WhenCountingTheBlockedMessageFails()
    {
        _repoMock.Setup(r => r.IncrementBlockedAsync(AgentId, December)).ThrowsAsync(new InvalidOperationException("db"));

        await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));
    }

    // ---------- DebitAsync ----------

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task DebitAsync_ShouldIgnore_WhenTokensAreNotPositive(long tokens)
    {
        var lot = AddLot(TokenLotSource.Plan, 1_000_000);

        await _sut.DebitAsync(AgentId, tokens);

        Assert.Equal(0, lot.TokensUsed);
        _repoMock.Verify(r => r.AddUsedAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DebitAsync_ShouldAddTheTokensToTheMonthStatistics()
    {
        AddLot(TokenLotSource.Plan, 1_000_000);

        await _sut.DebitAsync(AgentId, 1_500);

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, 0), Times.Once);
        _repoMock.Verify(r => r.AddUsedAsync(AgentId, December, 1_500), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldConsumeTheLotThatExpiresFirst_PlanBeforePurchaseOnTheSameDate()
    {
        var expires = Now.AddDays(10);
        var purchase = AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: expires);
        var plan = AddLot(TokenLotSource.Plan, 1_000_000, expiresAt: expires);
        var later = AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: Now.AddDays(20));

        await _sut.DebitAsync(AgentId, 1_200_000);

        Assert.Equal(1_000_000, plan.TokensUsed);
        Assert.Equal(200_000, purchase.TokensUsed);
        Assert.Equal(0, later.TokensUsed);
    }

    [Fact]
    public async Task DebitAsync_ShouldForgiveTheExcess_AndNeverGoNegative()
    {
        var lot = AddLot(TokenLotSource.Plan, 1_000_000, used: 990_000);

        await _sut.DebitAsync(AgentId, 50_000);

        Assert.Equal(1_000_000, lot.TokensUsed);
        Assert.Equal(0, lot.Unused);
        _repoMock.Verify(r => r.AddUsedAsync(AgentId, December, 50_000), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotTouchExpiredRevokedOrScheduledLots()
    {
        var expired = AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: Now.AddSeconds(-1));
        var revoked = AddLot(TokenLotSource.Purchase, 5_000_000, revokedAt: Now.AddDays(-1));
        var scheduled = AddLot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddDays(1), expiresAt: Now.AddDays(31));

        await _sut.DebitAsync(AgentId, 100);

        Assert.Equal(0, expired.TokensUsed);
        Assert.Equal(0, revoked.TokensUsed);
        Assert.Equal(0, scheduled.TokensUsed);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotThrow_WhenTheLotDebitFails()
    {
        var lots = new Mock<IAgentTokenLotRepository<AgentTokenLot>>();
        lots.Setup(r => r.DebitAsync(AgentId, It.IsAny<long>(), It.IsAny<DateTime>())).ThrowsAsync(new InvalidOperationException("db"));

        await CreateSut(lots.Object).DebitAsync(AgentId, 100);

        _repoMock.Verify(r => r.AddUsedAsync(AgentId, December, 100), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotThrow_WhenTheMonthStatisticsFail()
    {
        _repoMock.Setup(r => r.EnsurePeriodAsync(AgentId, December, It.IsAny<long>())).ThrowsAsync(new InvalidOperationException("db"));
        var lot = AddLot(TokenLotSource.Plan, 1_000_000);

        await _sut.DebitAsync(AgentId, 100);

        Assert.Equal(100, lot.TokensUsed);
    }

    // ---------- GetStatusAsync ----------

    [Theory]
    [InlineData(0, "exhausted")]
    [InlineData(99_999, "low")]     // abaixo de 10% da quota do periodo do Pro (1.000.000)
    [InlineData(100_000, "ok")]
    [InlineData(1_000_000, "ok")]
    public void StatusFor_ShouldClassifyTheBalance(long available, string expected)
    {
        Assert.Equal(expected, TokenQuotaService.StatusFor(available, 1_000_000));
    }

    [Fact]
    public void StatusFor_ShouldNotBeLow_WithoutAPlanQuota()
    {
        Assert.Equal("ok", TokenQuotaService.StatusFor(1, 0));
    }

    [Fact]
    public async Task GetStatusAsync_ShouldReportPlanAndPurchasedSeparately_WithTheNextExpiration()
    {
        AddLot(TokenLotSource.Plan, 1_000_000, used: 400_000, expiresAt: Now.AddDays(3));
        AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: Now.AddDays(20));
        AddLot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddDays(3), expiresAt: Now.AddDays(33));
        ArrangeBalance(used: 400_000, blocked: 2);

        var info = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.True(info.AppliesToAgent);
        Assert.Equal(600_000, info.PlanTokens);
        Assert.Equal(5_000_000, info.PurchasedTokens);
        Assert.Equal(5_600_000, info.AvailableTokens);
        Assert.Equal(Now.AddDays(3), info.NextExpiration!.ExpiresAt);
        Assert.Equal(600_000, info.NextExpiration.Tokens);
        Assert.Equal(Now.AddDays(3), info.NextPlanCredit!.StartsAt);
        Assert.Equal(1_000_000, info.NextPlanCredit.Tokens);
        Assert.Equal(1_000_000, info.PlanPeriodTokens);
        Assert.Equal("ok", info.Status);
        Assert.Equal(400_000, info.MonthUsedTokens);
        Assert.Equal(2, info.BlockedMessages);
        Assert.False(info.Frozen);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldBeExhausted_WithoutValidLots_AndWithoutTheMonthRow()
    {
        var info = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(0, info.AvailableTokens);
        Assert.Null(info.NextExpiration);
        Assert.Null(info.NextPlanCredit);
        Assert.Equal("exhausted", info.Status);
        Assert.Equal(0, info.MonthUsedTokens);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldReportFrozen()
    {
        _freezeMock.Setup(f => f.GetAsync(_agent)).ReturnsAsync(new AgentFreezeState(true, new DateOnly(2026, 12, 6)));

        var info = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.True(info.Frozen);
    }

    // ---------- Feature 033 (T035): ordem de consumo, validade e perdao ----------

    [Fact]
    public async Task DebitAsync_ShouldSpillOverToTheNextLot_InExpirationOrder()
    {
        var plan = AddLot(TokenLotSource.Plan, 1_000_000, used: 900_000, expiresAt: Now.AddDays(2));
        var soon = AddLot(TokenLotSource.Purchase, 500_000, expiresAt: Now.AddDays(5));
        var late = AddLot(TokenLotSource.Purchase, 500_000, expiresAt: Now.AddDays(25));

        await _sut.DebitAsync(AgentId, 700_000);

        Assert.Equal(1_000_000, plan.TokensUsed);
        Assert.Equal(500_000, soon.TokensUsed);
        Assert.Equal(100_000, late.TokensUsed);
    }

    [Fact]
    public async Task DebitAsync_ShouldPreferThePlanLot_OverAnOlderPurchase_WhenBothExpireTogether()
    {
        var expires = Now.AddDays(4);
        var purchaseFirst = AddLot(TokenLotSource.Purchase, 300_000, expiresAt: expires);
        var purchaseSecond = AddLot(TokenLotSource.Purchase, 300_000, expiresAt: expires);
        var plan = AddLot(TokenLotSource.Plan, 200_000, expiresAt: expires);

        await _sut.DebitAsync(AgentId, 400_000);

        // Plano primeiro; entre duas compras com a mesma data, a mais antiga (lot_id menor).
        Assert.Equal(200_000, plan.TokensUsed);
        Assert.Equal(200_000, purchaseFirst.TokensUsed);
        Assert.Equal(0, purchaseSecond.TokensUsed);
    }

    [Fact]
    public async Task DebitAsync_ShouldPreferAPurchaseThatExpiresFirst_OverThePlan()
    {
        var purchase = AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: Now.AddDays(1));
        var plan = AddLot(TokenLotSource.Plan, 1_000_000, expiresAt: Now.AddDays(20));

        await _sut.DebitAsync(AgentId, 10_000);

        Assert.Equal(10_000, purchase.TokensUsed);
        Assert.Equal(0, plan.TokensUsed);
    }

    [Fact]
    public async Task DebitAsync_ShouldRespectTheValidityBoundaries()
    {
        // Vence exatamente agora: ja nao vale. Libera exatamente agora: ja vale.
        var endsNow = AddLot(TokenLotSource.Plan, 1_000_000, expiresAt: Now);
        var startsNow = AddLot(TokenLotSource.Plan, 1_000_000, startsAt: Now, expiresAt: Now.AddDays(30));

        await _sut.DebitAsync(AgentId, 1_000);

        Assert.Equal(0, endsNow.TokensUsed);
        Assert.Equal(1_000, startsNow.TokensUsed);
    }

    [Fact]
    public async Task DebitAsync_ShouldForgiveEverything_WithoutValidLots_AndStillCountTheMonth()
    {
        var expired = AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: Now.AddDays(-1));

        await _sut.DebitAsync(AgentId, 2_000);

        Assert.Equal(0, expired.TokensUsed);
        _repoMock.Verify(r => r.AddUsedAsync(AgentId, December, 2_000), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldLogTheForgivenExcess_AsAWarning()
    {
        var sink = new LogSink();
        var sut = new TokenQuotaService(_lots, _repoMock.Object, _agentsMock.Object,
            AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), _freezeMock.Object, new ListLogger<TokenQuotaService>(sink), () => Now);
        var plan = AddLot(TokenLotSource.Plan, 1_000_000, used: 990_000);
        var purchase = AddLot(TokenLotSource.Purchase, 5_000, expiresAt: Now.AddDays(29));

        await sut.DebitAsync(AgentId, 50_000);

        Assert.Equal(1_000_000, plan.TokensUsed);
        Assert.Equal(5_000, purchase.TokensUsed);
        var warning = Assert.Single(sink.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Contains("Forgiven=35000", warning.Text);
        Assert.All(_lots.Items, l => Assert.True(l.TokensUsed <= l.TokensGranted));
    }

    [Fact]
    public async Task DebitAsync_ShouldNotLogAnExcess_WhenTheLotsCoverTheTokens()
    {
        var sink = new LogSink();
        var sut = new TokenQuotaService(_lots, _repoMock.Object, _agentsMock.Object,
            AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), _freezeMock.Object, new ListLogger<TokenQuotaService>(sink), () => Now);
        AddLot(TokenLotSource.Plan, 1_000_000);

        await sut.DebitAsync(AgentId, 50_000);

        Assert.DoesNotContain(sink.Entries, e => e.Level >= Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldBlock_WhileTheNextPlanLotIsScheduled_AndPassOnceItStarts()
    {
        var now = Now;
        var sut = new TokenQuotaService(_lots, _repoMock.Object, _agentsMock.Object,
            AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), _freezeMock.Object, NullLogger<TokenQuotaService>.Instance, () => now);
        AddLot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddHours(2), expiresAt: Now.AddDays(30));

        await Assert.ThrowsAsync<TokenQuotaExceededException>(() => sut.EnsureAvailableAsync(AgentId));

        now = Now.AddHours(2);
        await sut.EnsureAvailableAsync(AgentId);
        _repoMock.Verify(r => r.IncrementBlockedAsync(AgentId, December), Times.Once);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldBlock_WhenTheOnlyLotExpired()
    {
        AddLot(TokenLotSource.Purchase, 5_000_000, startsAt: Now.AddHours(-720), expiresAt: Now.AddSeconds(-1));

        var ex = await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));

        Assert.NotNull(ex);
        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, 0), Times.Once);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldBeLow_BelowTenPercentOfThePlanPeriod()
    {
        // Pro: 1.000.000 por periodo; 99.999 disponiveis = abaixo de 10%.
        AddLot(TokenLotSource.Plan, 1_000_000, used: 950_000);
        AddLot(TokenLotSource.Purchase, 49_999, expiresAt: Now.AddDays(29));

        var info = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(99_999, info.AvailableTokens);
        Assert.Equal("low", info.Status);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldBeExhausted_WithOnlyAScheduledPlanLot_ShowingTheNextCredit()
    {
        AddLot(TokenLotSource.Plan, 1_000_000, used: 1_000_000, expiresAt: Now.AddHours(3));
        AddLot(TokenLotSource.Plan, 1_000_000, startsAt: Now.AddHours(3), expiresAt: Now.AddDays(30));

        var info = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(0, info.AvailableTokens);
        Assert.Equal("exhausted", info.Status);
        Assert.Null(info.NextExpiration);
        Assert.Equal(Now.AddHours(3), info.NextPlanCredit!.StartsAt);
        Assert.Equal(1_000_000, info.NextPlanCredit.Tokens);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldNotBeLow_OnAPlanWithoutTokens()
    {
        _agent.PlanKey = "basic";
        AddLot(TokenLotSource.Purchase, 1_000, expiresAt: Now.AddDays(29));

        var info = await _sut.GetStatusAsync(AgentId, appliesToAgent: false);

        Assert.False(info.AppliesToAgent);
        Assert.Equal(0, info.PlanPeriodTokens);
        Assert.Equal("ok", info.Status);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldSumEveryLotThatExpiresAtTheNextExpiration()
    {
        var expires = Now.AddDays(2);
        AddLot(TokenLotSource.Plan, 1_000_000, used: 250_000, expiresAt: expires);
        AddLot(TokenLotSource.Purchase, 100_000, expiresAt: expires);
        AddLot(TokenLotSource.Purchase, 5_000_000, expiresAt: Now.AddDays(20));

        var info = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(expires, info.NextExpiration!.ExpiresAt);
        Assert.Equal(850_000, info.NextExpiration.Tokens);
        Assert.Equal(5_850_000, info.AvailableTokens);
    }
}
