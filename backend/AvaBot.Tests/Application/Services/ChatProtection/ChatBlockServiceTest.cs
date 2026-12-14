using Moq;
using Xunit;
using AvaBot.Application.Services.Chat;
using AvaBot.Domain.Enums;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;

namespace AvaBot.Tests.Application.Services.ChatProtection;

/// <summary>Feature 040 (US6): resumo das perguntas bloqueadas hoje e no periodo, por motivo e por canal.</summary>
public class ChatBlockServiceTest
{
    private readonly ChatTestFactory _f = new();

    [Fact]
    public async Task GetSummaryAsync_ShouldGroupTodayAndThePeriod()
    {
        var today = BrasiliaDay.For(DateTime.UtcNow);
        _f.Blocks.Setup(b => b.ListAsync(7, today.AddDays(-29), today)).ReturnsAsync(new List<ChatBlockCount>
        {
            new(today, AiUsageChannel.Widget, "rate", 4),
            new(today, AiUsageChannel.Telegram, "rate", 1),
            new(today.AddDays(-3), AiUsageChannel.Widget, "daily_cap", 10),
        });

        var summary = await _f.BlockService().GetSummaryAsync(7, 30);

        Assert.Equal(30, summary.Days);
        Assert.Equal(5, summary.Today.Total);
        Assert.Equal(5, summary.Today.ByReason["rate"]);
        Assert.Equal(15, summary.Period.Total);
        Assert.Equal(14, summary.Period.ByChannel["widget"]);
        Assert.Equal(1, summary.Period.ByChannel["telegram"]);
        Assert.Equal(10, summary.Period.ByReason["daily_cap"]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(500, 90)]
    public async Task GetSummaryAsync_ShouldClampTheDays(int asked, int expected) =>
        Assert.Equal(expected, (await _f.BlockService().GetSummaryAsync(7, asked)).Days);

    [Fact]
    public async Task RecordAsync_ShouldNeverThrow()
    {
        _f.Blocks.Setup(b => b.IncrementAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<AiUsageChannel>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException());

        await _f.BlockService().RecordAsync(7, AiUsageChannel.Widget, ChatRefusalReason.Rate);
    }
}
