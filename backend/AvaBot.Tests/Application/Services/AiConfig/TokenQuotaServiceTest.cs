using Xunit;
using Moq;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Domain.Models;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.Application.Services.AiConfig;

public class TokenQuotaServiceTest
{
    private const long AgentId = 4;
    private const long Quota = 1_000_000;

    // 2026-12-07 15:00 UTC = 12:00 em Brasilia: periodo de dezembro.
    private static readonly DateTime Now = new(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly December = new(2026, 12, 1);

    private readonly Mock<IAgentTokenBalanceRepository<AgentTokenBalance>> _repoMock = new();
    private readonly TokenQuotaService _sut;

    public TokenQuotaServiceTest()
    {
        // Feature 028: a cota mensal vem do plano; o Pro tem 1.000.000 (= Quota), sem saldo avulso.
        _repoMock.Setup(r => r.GetAgentQuotaStateAsync(AgentId)).ReturnsAsync(new AgentQuotaState("pro", 0));
        _sut = new TokenQuotaService(
            _repoMock.Object,
            AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(),
            NullLogger<TokenQuotaService>.Instance,
            () => Now);
    }

    private void ArrangeBalance(long used, int blocked = 0, long quota = Quota) =>
        _repoMock.Setup(r => r.GetAsync(AgentId, December)).ReturnsAsync(new AgentTokenBalance
        {
            AgentId = AgentId,
            PeriodStart = December,
            QuotaTokens = quota,
            UsedTokens = used,
            BlockedMessages = blocked
        });

    // ---------- Periodo (UTC-3) ----------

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
    public async Task EnsureAvailableAsync_ShouldPass_WhenThereIsBalance()
    {
        ArrangeBalance(used: Quota - 1);

        await _sut.EnsureAvailableAsync(AgentId);

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, Quota), Times.Once);
        _repoMock.Verify(r => r.IncrementBlockedAsync(It.IsAny<long>(), It.IsAny<DateOnly>()), Times.Never);
    }

    [Theory]
    [InlineData(Quota)]
    [InlineData(Quota + 500)]
    public async Task EnsureAvailableAsync_ShouldThrowAndCountTheBlockedMessage_WhenUsedReachesTheQuota(long used)
    {
        ArrangeBalance(used);

        var ex = await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));

        Assert.Equal(AgentId, ex.AgentId);
        _repoMock.Verify(r => r.IncrementBlockedAsync(AgentId, December), Times.Once);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldStillThrowQuotaExceeded_WhenCountingTheBlockedMessageFails()
    {
        ArrangeBalance(used: Quota);
        _repoMock.Setup(r => r.IncrementBlockedAsync(AgentId, December)).ThrowsAsync(new Exception("db fora"));

        await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldPass_WhenTheMonthRowIsNotReadable()
    {
        // Sem linha legivel, vale a cota cheia do mes (saldo renovado).
        _repoMock.Setup(r => r.GetAsync(AgentId, December)).ReturnsAsync((AgentTokenBalance?)null);

        await _sut.EnsureAvailableAsync(AgentId);

        _repoMock.Verify(r => r.IncrementBlockedAsync(It.IsAny<long>(), It.IsAny<DateOnly>()), Times.Never);
    }

    // ---------- DebitAsync ----------

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task DebitAsync_ShouldIgnore_WhenTokensAreNotPositive(long tokens)
    {
        await _sut.DebitAsync(AgentId, tokens);

        _repoMock.Verify(r => r.EnsurePeriodAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>()), Times.Never);
        _repoMock.Verify(r => r.AddUsedAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DebitAsync_ShouldAddTheTokensToTheCurrentMonth()
    {
        await _sut.DebitAsync(AgentId, 130);

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, Quota), Times.Once);
        _repoMock.Verify(r => r.AddUsedAsync(AgentId, December, 130), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotThrow_WhenTheRepositoryFails()
    {
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 130)).ThrowsAsync(new Exception("db fora"));

        var ex = await Record.ExceptionAsync(() => _sut.DebitAsync(AgentId, 130));

        Assert.Null(ex);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotThrow_WhenCreatingTheMonthRowFails()
    {
        _repoMock.Setup(r => r.EnsurePeriodAsync(AgentId, December, Quota)).ThrowsAsync(new Exception("db fora"));

        var ex = await Record.ExceptionAsync(() => _sut.DebitAsync(AgentId, 130));

        Assert.Null(ex);
    }

    // ---------- GetStatusAsync ----------

    [Theory]
    [InlineData(0, "ok")]
    [InlineData(900_000, "ok")]        // restam exatamente 10%: ainda ok
    [InlineData(900_001, "low")]       // abaixo de 10%
    [InlineData(999_999, "low")]
    [InlineData(1_000_000, "exhausted")]
    [InlineData(1_200_000, "exhausted")]
    public async Task GetStatusAsync_ShouldClassifyTheBalance(long used, string expected)
    {
        ArrangeBalance(used);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(expected, status.Status);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldReportThePeriodRenewalAndCounters()
    {
        ArrangeBalance(used: 250_000, blocked: 3);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: false);

        Assert.False(status.AppliesToAgent);
        Assert.Equal("2026-12-01", status.PeriodStart);
        Assert.Equal("2027-01-01", status.RenewsAt);
        Assert.Equal(Quota, status.QuotaTokens);
        Assert.Equal(250_000, status.UsedTokens);
        Assert.Equal(750_000, status.RemainingTokens);
        Assert.Equal(3, status.BlockedMessages);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldNeverReportNegativeRemaining()
    {
        ArrangeBalance(used: Quota + 5_000);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(0, status.RemainingTokens);
    }

    // ---------- Cota por plano (feature 028, T015) ----------

    private void ArrangePlan(string? planKey, long extra = 0) =>
        _repoMock.Setup(r => r.GetAgentQuotaStateAsync(AgentId))
            .ReturnsAsync(planKey == null ? null : new AgentQuotaState(planKey, extra));

    [Theory]
    [InlineData("free", 0)]
    [InlineData("basic", 0)]
    [InlineData("pro", 1_000_000)]
    [InlineData("business", 3_000_000)]
    [InlineData("business_bi", 5_000_000)]
    [InlineData("max", 10_000_000)]
    [InlineData("desconhecido", 0)]
    public async Task EnsureAvailableAsync_ShouldCreateTheMonthWithThePlanQuota(string planKey, long expectedQuota)
    {
        ArrangePlan(planKey, extra: 1);

        await _sut.EnsureAvailableAsync(AgentId);

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, expectedQuota), Times.Once);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldUseTheFreeQuota_WhenTheAgentStateIsMissing()
    {
        ArrangePlan(null);

        await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, 0), Times.Once);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldStartTheProMonthWithOneMillion()
    {
        ArrangePlan("pro");
        _repoMock.Setup(r => r.GetAsync(AgentId, December)).ReturnsAsync((AgentTokenBalance?)null);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(1_000_000, status.MonthlyQuotaTokens);
        Assert.Equal(1_000_000, status.RemainingTokens);
        Assert.Equal("ok", status.Status);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldStartTheFreeMonthWithZero_AndBeExhaustedWithoutExtra()
    {
        ArrangePlan("free");
        _repoMock.Setup(r => r.GetAsync(AgentId, December)).ReturnsAsync((AgentTokenBalance?)null);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(0, status.MonthlyQuotaTokens);
        Assert.Equal(0, status.RemainingTokens);
        Assert.Equal("exhausted", status.Status);
    }

    // ---------- Mensal e avulso (feature 028, T056) ----------

    [Fact]
    public async Task EnsureAvailableAsync_ShouldThrowQuotaExceeded_WhenThereIsNoMonthlyNorExtraBalance()
    {
        ArrangePlan("free", extra: 0);
        ArrangeBalance(used: 0, quota: 0);

        var ex = await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));

        // Todos os canais trocam essa excecao por "Sistema nao disponivel".
        Assert.True(AiServiceUnavailable.Is(ex));
        _repoMock.Verify(r => r.IncrementBlockedAsync(AgentId, December), Times.Once);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldPass_WhenOnlyTheExtraBalanceIsLeft()
    {
        ArrangePlan("free", extra: 1_000_000);
        ArrangeBalance(used: 0, quota: 0);

        await _sut.EnsureAvailableAsync(AgentId);

        _repoMock.Verify(r => r.IncrementBlockedAsync(It.IsAny<long>(), It.IsAny<DateOnly>()), Times.Never);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldPass_WhenTheMonthlyIsExhaustedButThereIsExtra()
    {
        ArrangePlan("pro", extra: 50);
        ArrangeBalance(used: Quota + 10);

        await _sut.EnsureAvailableAsync(AgentId);

        _repoMock.Verify(r => r.IncrementBlockedAsync(It.IsAny<long>(), It.IsAny<DateOnly>()), Times.Never);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotTouchTheExtra_WhenTheMonthlyCoversTheConsumption()
    {
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 300)).ReturnsAsync(new TokenBalanceAfterDebit(500_300, Quota));

        await _sut.DebitAsync(AgentId, 300);

        _repoMock.Verify(r => r.DebitExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotTouchTheExtra_WhenTheConsumptionReachesExactlyTheQuota()
    {
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 300)).ReturnsAsync(new TokenBalanceAfterDebit(Quota, Quota));

        await _sut.DebitAsync(AgentId, 300);

        _repoMock.Verify(r => r.DebitExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DebitAsync_ShouldDebitOnlyTheExcessFromTheExtra_WhenTheMonthlyRunsOut()
    {
        ArrangePlan("pro", extra: 5_000);
        // Antes: 999.900 usados; a consulta gastou 300; 200 passaram da cota.
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 300)).ReturnsAsync(new TokenBalanceAfterDebit(Quota + 200, Quota));

        await _sut.DebitAsync(AgentId, 300);

        _repoMock.Verify(r => r.DebitExtraAsync(AgentId, 200), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldDebitEverythingFromTheExtra_WhenTheMonthlyWasAlreadyExhausted()
    {
        ArrangePlan("pro", extra: 5_000);
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 300)).ReturnsAsync(new TokenBalanceAfterDebit(Quota + 10_000, Quota));

        await _sut.DebitAsync(AgentId, 300);

        _repoMock.Verify(r => r.DebitExtraAsync(AgentId, 300), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldDebitEverythingFromTheExtra_WhenThePlanHasNoMonthlyTokens()
    {
        ArrangePlan("free", extra: 1_000_000);
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 300)).ReturnsAsync(new TokenBalanceAfterDebit(300, 0));

        await _sut.DebitAsync(AgentId, 300);

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, 0), Times.Once);
        _repoMock.Verify(r => r.DebitExtraAsync(AgentId, 300), Times.Once);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotDebitTheExtra_WhenTheMonthRowIsMissing()
    {
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 300)).ReturnsAsync((TokenBalanceAfterDebit?)null);

        await _sut.DebitAsync(AgentId, 300);

        _repoMock.Verify(r => r.DebitExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task DebitAsync_ShouldNotThrow_WhenDebitingTheExtraFails()
    {
        _repoMock.Setup(r => r.AddUsedAsync(AgentId, December, 300)).ReturnsAsync(new TokenBalanceAfterDebit(Quota + 300, Quota));
        _repoMock.Setup(r => r.DebitExtraAsync(AgentId, 300)).ThrowsAsync(new Exception("db fora"));

        Assert.Null(await Record.ExceptionAsync(() => _sut.DebitAsync(AgentId, 300)));
    }

    [Fact]
    public async Task GetStatusAsync_ShouldReportMonthlyAndExtraSeparately()
    {
        ArrangePlan("pro", extra: 2_000_000);
        ArrangeBalance(used: 400_000);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(Quota, status.MonthlyQuotaTokens);
        Assert.Equal(400_000, status.MonthlyUsedTokens);
        Assert.Equal(600_000, status.MonthlyRemainingTokens);
        Assert.Equal(2_000_000, status.ExtraTokens);
        Assert.Equal(2_600_000, status.RemainingTokens);
        Assert.Equal("ok", status.Status);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldBeOk_WhenTheMonthlyIsExhaustedButThereIsExtra()
    {
        ArrangePlan("pro", extra: 1_000);
        ArrangeBalance(used: Quota + 50);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(0, status.MonthlyRemainingTokens);
        Assert.Equal(1_000, status.RemainingTokens);
        Assert.Equal("ok", status.Status);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldNotBeLow_WhenTheMonthlyIsLowButThereIsExtra()
    {
        ArrangePlan("pro", extra: 10);
        ArrangeBalance(used: 999_999);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal("ok", status.Status);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldKeepTheExtra_WhenTheMonthTurns()
    {
        // Janeiro: linha nova do mes com a cota cheia; o avulso fica no agente e nao expira.
        var january = new DateOnly(2027, 1, 1);
        var sut = new TokenQuotaService(_repoMock.Object, AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(),
            NullLogger<TokenQuotaService>.Instance, () => new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc));
        ArrangePlan("pro", extra: 700_000);
        _repoMock.Setup(r => r.GetAsync(AgentId, january)).ReturnsAsync((AgentTokenBalance?)null);

        var status = await sut.GetStatusAsync(AgentId, appliesToAgent: true);

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, january, Quota), Times.Once);
        Assert.Equal("2027-01-01", status.PeriodStart);
        Assert.Equal(Quota, status.MonthlyRemainingTokens);
        Assert.Equal(700_000, status.ExtraTokens);
        Assert.Equal(Quota + 700_000, status.RemainingTokens);
    }

    [Fact]
    public async Task GetStatusAsync_ShouldNotSubtractANegativeExtra_FromTheMonthlyRemaining()
    {
        // research R8: uma resposta em andamento pode deixar o avulso negativo; o proximo pacote cobre.
        ArrangePlan("pro", extra: -200);
        ArrangeBalance(used: 400_000);

        var status = await _sut.GetStatusAsync(AgentId, appliesToAgent: true);

        Assert.Equal(600_000, status.MonthlyRemainingTokens);
        Assert.Equal(600_000, status.RemainingTokens);
    }

    [Fact]
    public async Task EnsureAvailableAsync_ShouldThrow_WhenTheMonthlyIsExhaustedAndTheExtraIsNegative()
    {
        ArrangePlan("pro", extra: -200);
        ArrangeBalance(used: Quota);

        await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _sut.EnsureAvailableAsync(AgentId));
    }
}
