using Moq;
using Xunit;
using AvaBot.Domain.Models;

namespace AvaBot.Tests.Application.Services.ChatProtection;

/// <summary>Feature 040 (US4): teto diario = % da cota mensal do plano; padrao 10%; 1 a 100.</summary>
public class DailyCapServiceTest
{
    private readonly ChatTestFactory _f = new();

    [Theory]
    [InlineData("pro", null, 100_000)]        // 1M x 10%
    [InlineData("pro", (short)25, 250_000)]
    [InlineData("max", (short)100, 10_000_000)]
    [InlineData("free", null, 100_000)]       // sem cota mensal: base de 1M
    [InlineData("basic", (short)50, 500_000)]
    public void CapTokensFor_ShouldUseThePlanQuotaAndThePercent(string plan, short? percent, long expected)
    {
        var agent = new Agent { AgentId = 7, PlanKey = plan, DailyPublicCapPercent = percent };

        Assert.Equal(expected, _f.DailyCap().CapTokensFor(agent));
    }

    [Fact]
    public async Task CheckAsync_ShouldReachTheCap_OnlyWhenTheDayUsageGetsThere()
    {
        var agent = new Agent { AgentId = 7, PlanKey = "pro" };
        _f.DailyUsage.Setup(u => u.GetPublicTokensAsync(7, It.IsAny<DateOnly>())).ReturnsAsync(99_999);
        Assert.False((await _f.DailyCap().CheckAsync(agent)).Reached);

        _f.DailyUsage.Setup(u => u.GetPublicTokensAsync(7, It.IsAny<DateOnly>())).ReturnsAsync(100_000);
        Assert.True((await _f.DailyCap().CheckAsync(agent)).Reached);
    }

    [Fact]
    public async Task Today_ShouldFollowBrasilia()
    {
        _f.UtcNow = new DateTime(2026, 12, 14, 2, 59, 0, DateTimeKind.Utc); // 23:59 do dia 13 em Brasilia
        var agent = new Agent { AgentId = 7, PlanKey = "pro" };

        await _f.DailyCap().CheckAsync(agent);

        _f.DailyUsage.Verify(u => u.GetPublicTokensAsync(7, new DateOnly(2026, 12, 13)), Times.Once);
        Assert.Equal(new DateTime(2026, 12, 14, 3, 0, 0, DateTimeKind.Utc), _f.DailyCap().ResetAtUtc);
    }
}
