using Moq;
using Xunit;
using AvaBot.Application.Services.Chat;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.ChatProtection;

/// <summary>
/// Feature 040: toda pergunta passa pelo ChatGuard antes da IA. Ordem: tamanho, total da conversa, ritmo, teto diario e
/// saldo. Cada recusa conta o bloqueio com motivo e canal.
/// </summary>
public class ChatGuardTest
{
    private readonly ChatTestFactory _f = new();
    private static Agent Agent(string plan = "pro", AiMode mode = AiMode.AvaBot) =>
        new() { AgentId = 7, Name = "Ava", PlanKey = plan, AiMode = mode, OwnerUserId = 3 };

    private void VerifyBlocked(AiUsageChannel channel, ChatRefusalReason reason) =>
        _f.Blocks.Verify(b => b.IncrementAsync(7, It.IsAny<DateOnly>(), channel, reason.ToKey()), Times.Once);

    [Fact]
    public async Task CheckAsync_ShouldAccept_ANormalQuestion()
    {
        await _f.Guard().CheckAsync(Agent(), 40, AiUsageChannel.Widget, "Qual o horário?");

        _f.Blocks.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(AiUsageChannel.Widget)]
    [InlineData(AiUsageChannel.Telegram)]
    [InlineData(AiUsageChannel.Panel)]
    public async Task CheckAsync_ShouldRefuse_AQuestionAboveTheMaxSize_InEveryChannel(AiUsageChannel channel)
    {
        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() =>
            _f.Guard().CheckAsync(Agent(), 40, channel, new string('a', 2001), "555"));

        Assert.Equal(ChatRefusalReason.Size, ex.Reason);
        Assert.Contains("2.000", ex.UserMessage);
        VerifyBlocked(channel, ChatRefusalReason.Size);
    }

    [Fact]
    public async Task CheckAsync_ShouldAccept_ExactlyTheMaxSize() =>
        await _f.Guard().CheckAsync(Agent(), 40, AiUsageChannel.Widget, new string('a', 2000));

    [Fact]
    public async Task CheckAsync_ShouldRefuse_The11thQuestionInAMinute_OnlyForThatSession()
    {
        var guard = _f.Guard();
        for (var i = 0; i < 10; i++)
            await guard.CheckAsync(Agent(), 40, AiUsageChannel.Widget, "oi");

        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() => guard.CheckAsync(Agent(), 40, AiUsageChannel.Widget, "oi"));
        Assert.Equal(ChatRefusalReason.Rate, ex.Reason);
        Assert.True(ex.Notify);
        VerifyBlocked(AiUsageChannel.Widget, ChatRefusalReason.Rate);

        await guard.CheckAsync(Agent(), 41, AiUsageChannel.Widget, "oi"); // outra conversa segue livre
    }

    [Fact]
    public async Task CheckAsync_ShouldRefuse_AfterTheSessionTotal()
    {
        _f.Messages.Setup(m => m.CountUserMessagesAsync(40)).ReturnsAsync(100);

        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() => _f.Guard().CheckAsync(Agent(), 40, AiUsageChannel.Web, "oi"));

        Assert.Equal(ChatRefusalReason.SessionTotal, ex.Reason);
    }

    [Fact]
    public async Task CheckAsync_ShouldLimitTelegramByChat_AndWarnOnlyOncePerMinute()
    {
        var guard = _f.Guard();
        for (var i = 0; i < 10; i++)
            await guard.CheckAsync(Agent(), 40, AiUsageChannel.Telegram, "oi", "555");

        var first = await Assert.ThrowsAsync<ChatRefusedException>(() => guard.CheckAsync(Agent(), 40, AiUsageChannel.Telegram, "oi", "555"));
        var second = await Assert.ThrowsAsync<ChatRefusedException>(() => guard.CheckAsync(Agent(), 40, AiUsageChannel.Telegram, "oi", "555"));

        Assert.True(first.Notify);
        Assert.False(second.Notify);
        await guard.CheckAsync(Agent(), 40, AiUsageChannel.Telegram, "oi", "777"); // outro chat segue livre
    }

    [Fact]
    public async Task CheckAsync_ShouldNotApplyRateOrDailyCap_ToThePanel()
    {
        var guard = _f.Guard();
        _f.DailyUsage.Setup(u => u.GetPublicTokensAsync(7, It.IsAny<DateOnly>())).ReturnsAsync(long.MaxValue);

        for (var i = 0; i < 15; i++)
            await guard.CheckAsync(Agent(), 40, AiUsageChannel.Panel, "oi");
    }

    [Fact]
    public async Task CheckAsync_ShouldRefuse_WhenTheDailyCapIsReached_AndEmailTheOwnerOncePerDay()
    {
        // Pro: 1.000.000 tokens/mes; teto padrao de 10% = 100.000.
        _f.DailyUsage.Setup(u => u.GetPublicTokensAsync(7, It.IsAny<DateOnly>())).ReturnsAsync(100_000);
        _f.DailyUsage.SetupSequence(u => u.TryMarkNotifiedAsync(7, It.IsAny<DateOnly>(), DailyNotice.DailyCap))
            .ReturnsAsync(true).ReturnsAsync(false);
        _f.Users.Setup(u => u.GetByIdAsync(3)).ReturnsAsync(new User { UserId = 3, Name = "Dona", Email = "dona@x.com" });
        var guard = _f.Guard();

        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() => guard.CheckAsync(Agent(), 40, AiUsageChannel.Whatsapp, "oi", "5511"));
        await Assert.ThrowsAsync<ChatRefusedException>(() => guard.CheckAsync(Agent(), 41, AiUsageChannel.Widget, "oi"));

        Assert.Equal(ChatRefusalReason.DailyCap, ex.Reason);
        _f.Emails.Verify(e => e.EnqueueDailyCapReached(It.Is<User>(u => u.UserId == 3), It.IsAny<Agent>(), 100_000, It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task CheckAsync_ShouldApplyTheDailyCap_ToOwnKeyAgents()
    {
        _f.DailyUsage.Setup(u => u.GetPublicTokensAsync(7, It.IsAny<DateOnly>())).ReturnsAsync(100_000);

        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() =>
            _f.Guard().CheckAsync(Agent(mode: AiMode.Own), 40, AiUsageChannel.Widget, "oi"));

        Assert.Equal(ChatRefusalReason.DailyCap, ex.Reason);
        _f.Quota.Verify(q => q.EnsureAvailableAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CheckAsync_ShouldCountTheBlock_AndEmailTheOwner_WhenTheBalanceIsExhausted()
    {
        _f.Quota.Setup(q => q.EnsureAvailableAsync(7, It.IsAny<CancellationToken>())).ThrowsAsync(new TokenQuotaExceededException(7));
        _f.DailyUsage.Setup(u => u.TryMarkNotifiedAsync(7, It.IsAny<DateOnly>(), DailyNotice.Exhausted)).ReturnsAsync(true);
        _f.Users.Setup(u => u.GetByIdAsync(3)).ReturnsAsync(new User { UserId = 3, Name = "Dona", Email = "dona@x.com" });

        await Assert.ThrowsAsync<TokenQuotaExceededException>(() => _f.Guard().CheckAsync(Agent(), 40, AiUsageChannel.Widget, "oi"));

        VerifyBlocked(AiUsageChannel.Widget, ChatRefusalReason.Balance);
        _f.Emails.Verify(e => e.EnqueueTokenBalanceExhausted(It.IsAny<User>(), It.IsAny<Agent>()), Times.Once);
    }

    [Fact]
    public async Task CheckAsync_ShouldEmailTheOwner_WhenTheBalanceIsLow()
    {
        _f.Quota.Setup(q => q.GetStatusAsync(7, true)).ReturnsAsync(new TokenQuotaInfo { Status = "low", AvailableTokens = 5_000 });
        _f.DailyUsage.Setup(u => u.TryMarkNotifiedAsync(7, It.IsAny<DateOnly>(), DailyNotice.LowBalance)).ReturnsAsync(true);
        _f.Users.Setup(u => u.GetByIdAsync(3)).ReturnsAsync(new User { UserId = 3, Name = "Dona", Email = "dona@x.com" });

        await _f.Guard().CheckAsync(Agent(), 40, AiUsageChannel.Widget, "oi");

        _f.Emails.Verify(e => e.EnqueueTokenBalanceLow(It.IsAny<User>(), It.IsAny<Agent>(), 5_000), Times.Once);
    }

    [Fact]
    public async Task CheckAsync_ShouldNotFail_WhenTheBlockCountFails()
    {
        _f.Blocks.Setup(b => b.IncrementAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<AiUsageChannel>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("banco fora"));

        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() =>
            _f.Guard().CheckAsync(Agent(), 40, AiUsageChannel.Widget, new string('a', 3000)));

        Assert.Equal(ChatRefusalReason.Size, ex.Reason);
    }
}
