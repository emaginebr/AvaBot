using Xunit;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Services.ChatProtection;

/// <summary>Feature 040 (US3): limites de ritmo por conversa, contato, origem e conexoes simultaneas.</summary>
public class ChatRateLimiterTest
{
    private readonly ChatTestFactory _f = new();

    [Fact]
    public void TryStartSession_ShouldAllow20PerHourPerOriginAndAgent()
    {
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 20; i++)
            Assert.True(rate.TryStartSession(7, "200.1.2.3"));

        Assert.False(rate.TryStartSession(7, "200.1.2.3"));
        Assert.True(rate.TryStartSession(8, "200.1.2.3"));  // outro agente
        Assert.True(rate.TryStartSession(7, "200.9.9.9"));  // outra origem
    }

    [Fact]
    public void TryStartSession_ShouldNotLimit_WithoutAnOrigin()
    {
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 50; i++)
            Assert.True(rate.TryStartSession(7, null));
    }

    [Fact]
    public void TryOpenConnection_ShouldAllow5AtATime_AndFreeTheSlotOnDispose()
    {
        using var rate = _f.RateLimiter();
        var leases = Enumerable.Range(0, 5).Select(_ => rate.TryOpenConnection("200.1.2.3")).ToList();
        Assert.All(leases, Assert.NotNull);
        Assert.Null(rate.TryOpenConnection("200.1.2.3"));

        leases[0]!.Dispose();

        Assert.NotNull(rate.TryOpenConnection("200.1.2.3"));
    }

    [Fact]
    public void TryContactMessage_ShouldSeparateChannelsAndContacts()
    {
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 10; i++)
            Assert.True(rate.TryContactMessage(AiUsageChannel.Telegram, 7, "555"));

        Assert.False(rate.TryContactMessage(AiUsageChannel.Telegram, 7, "555"));
        Assert.True(rate.TryContactMessage(AiUsageChannel.Whatsapp, 7, "555"));
        Assert.True(rate.TryContactMessage(AiUsageChannel.Telegram, 7, "777"));
    }

    [Fact]
    public void ZeroLimit_ShouldMeanNoLimit()
    {
        _f.Limits.QuestionsPerMinutePerSession = 0;
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 100; i++)
            Assert.True(rate.TryQuestion(40));
    }
}
