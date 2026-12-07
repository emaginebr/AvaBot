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
        _sut = new TokenQuotaService(
            _repoMock.Object,
            Options.Create(new AvaBotModelsSettings { MonthlyTokenQuota = Quota }),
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

    [Fact]
    public async Task EnsureAvailableAsync_ShouldUseTheDefaultQuota_WhenTheSettingIsNotPositive()
    {
        var sut = new TokenQuotaService(_repoMock.Object,
            Options.Create(new AvaBotModelsSettings { MonthlyTokenQuota = 0 }),
            NullLogger<TokenQuotaService>.Instance, () => Now);

        await sut.EnsureAvailableAsync(AgentId);

        _repoMock.Verify(r => r.EnsurePeriodAsync(AgentId, December, AvaBotModelsSettings.DEFAULT_MONTHLY_TOKEN_QUOTA), Times.Once);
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
}
