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
            Assert.True(rate.TryStartSession(7, "200.1.2.3", 20));

        Assert.False(rate.TryStartSession(7, "200.1.2.3", 20));
        Assert.True(rate.TryStartSession(8, "200.1.2.3", 20));  // outro agente
        Assert.True(rate.TryStartSession(7, "200.9.9.9", 20));  // outra origem
    }

    [Fact]
    public void TryStartSession_ShouldNotLimit_WithoutAnOrigin()
    {
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 50; i++)
            Assert.True(rate.TryStartSession(7, null, 20));
    }

    [Fact]
    public void TryOpenConnection_ShouldAllow5AtATime_AndFreeTheSlotOnDispose()
    {
        using var rate = _f.RateLimiter();
        var leases = Enumerable.Range(0, 5).Select(_ => rate.TryOpenConnection(7, "200.1.2.3", 5)).ToList();
        Assert.All(leases, Assert.NotNull);
        Assert.Null(rate.TryOpenConnection(7, "200.1.2.3", 5));

        leases[0]!.Dispose();

        Assert.NotNull(rate.TryOpenConnection(7, "200.1.2.3", 5));
    }

    [Fact]
    public void TryContactMessage_ShouldSeparateChannelsAndContacts()
    {
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 10; i++)
            Assert.True(rate.TryContactMessage(AiUsageChannel.Telegram, 7, "555", 10));

        Assert.False(rate.TryContactMessage(AiUsageChannel.Telegram, 7, "555", 10));
        Assert.True(rate.TryContactMessage(AiUsageChannel.Whatsapp, 7, "555", 10));
        Assert.True(rate.TryContactMessage(AiUsageChannel.Telegram, 7, "777", 10));
    }

    [Fact]
    public void ZeroLimit_ShouldMeanNoLimit()
    {
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 100; i++)
            Assert.True(rate.TryQuestion(7, 40, 0));
    }
}
