using Moq;
using Xunit;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Chat;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.ChatProtection;

/// <summary>Feature 041: limites do atendimento por agente, com faixa fixa, padrao e registro das alteracoes.</summary>
public class AgentChatLimitsTest
{
    private const long OwnerId = 3;
    private const long MemberId = 9;
    private readonly ChatTestFactory _f = new();
    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly Agent _agent = new() { AgentId = 7, PlanKey = "pro", OwnerUserId = OwnerId };

    public AgentChatLimitsTest()
    {
        _agents.Setup(a => a.GetByIdAsync(7, OwnerId)).ReturnsAsync(_agent);
        _agents.Setup(a => a.GetByIdAsync(7, MemberId)).ReturnsAsync(_agent);
        _agents.Setup(a => a.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);
    }

    private ChatProtectionService Sut() => new(_agents.Object, _f.DailyCap(), _f.BlockService(), _f.AgentLimits(), _f.Changes.Object);

    [Fact]
    public void Describe_ShouldShowTheDefaults_ForAnAgentWithoutOwnValues()
    {
        var limits = _f.AgentLimits().Describe(_agent);

        Assert.Equal(5, limits.Count);
        Assert.All(limits, l => Assert.True(l.IsDefault));
        Assert.Equal(new[] { 10, 100, 20, 5, 10 }, limits.Select(l => l.Value));
    }

    [Fact]
    public void ValueFor_ShouldUseTheAgentValue_WhenSet()
    {
        _agent.SessionsPerHourPerOrigin = 3;

        Assert.Equal(3, _f.AgentLimits().ValueFor(_agent, AgentChatLimits.SessionsPerHourPerOrigin));
        Assert.Equal(5, _f.AgentLimits().ValueFor(_agent, AgentChatLimits.ConnectionsPerOrigin));
    }

    [Theory]
    [InlineData(nameof(ChatProtectionUpdateInfo.QuestionsPerMinute), 0)]
    [InlineData(nameof(ChatProtectionUpdateInfo.QuestionsPerMinute), 61)]
    [InlineData(nameof(ChatProtectionUpdateInfo.QuestionsPerSession), 9)]
    [InlineData(nameof(ChatProtectionUpdateInfo.QuestionsPerSession), 1001)]
    [InlineData(nameof(ChatProtectionUpdateInfo.SessionsPerHourPerOrigin), 501)]
    [InlineData(nameof(ChatProtectionUpdateInfo.ConnectionsPerOrigin), 51)]
    [InlineData(nameof(ChatProtectionUpdateInfo.MessagesPerMinutePerContact), 0)]
    public async Task Update_ShouldRefuseOutOfRange_AndChangeNothing(string field, int value)
    {
        var info = new ChatProtectionUpdateInfo();
        typeof(ChatProtectionUpdateInfo).GetProperty(field)!.SetValue(info, value);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut().UpdateAsync(7, info, OwnerId));

        Assert.Contains("entre", ex.Message);
        _agents.Verify(a => a.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _f.Changes.Verify(c => c.AddRangeAsync(It.IsAny<IReadOnlyCollection<AgentSecurityChange>>()), Times.Never);
    }

    [Fact]
    public async Task Update_ShouldSaveTheLimit_AndRecordOnlyWhatChanged()
    {
        IReadOnlyCollection<AgentSecurityChange>? recorded = null;
        _f.Changes.Setup(c => c.AddRangeAsync(It.IsAny<IReadOnlyCollection<AgentSecurityChange>>()))
            .Callback<IReadOnlyCollection<AgentSecurityChange>>(c => recorded = c).Returns(Task.CompletedTask);

        var result = await Sut().UpdateAsync(7, new ChatProtectionUpdateInfo { SessionsPerHourPerOrigin = 50 }, OwnerId);

        var limit = result.Limits.Single(l => l.Key == AgentChatLimits.SessionsPerHourPerOrigin);
        Assert.Equal(50, limit.Value);
        Assert.False(limit.IsDefault);
        var change = Assert.Single(recorded!);
        Assert.Equal((AgentChatLimits.SessionsPerHourPerOrigin, (int?)null, (int?)50, OwnerId),
            (change.Setting, change.OldValue, change.NewValue, change.UserId));
    }

    [Fact]
    public async Task Update_ShouldResetToDefault_WithNull()
    {
        _agent.QuestionsPerMinute = 30;

        var result = await Sut().UpdateAsync(7, new ChatProtectionUpdateInfo(), OwnerId);

        Assert.Null(_agent.QuestionsPerMinute);
        Assert.True(result.Limits.Single(l => l.Key == AgentChatLimits.QuestionsPerMinute).IsDefault);
        _f.Changes.Verify(c => c.AddRangeAsync(It.Is<IReadOnlyCollection<AgentSecurityChange>>(x =>
            x.Single().OldValue == 30 && x.Single().NewValue == null)), Times.Once);
    }

    [Fact]
    public async Task Update_ShouldNotSaveNorRecord_WhenNothingChanged()
    {
        await Sut().UpdateAsync(7, new ChatProtectionUpdateInfo(), OwnerId);

        _agents.Verify(a => a.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _f.Changes.Verify(c => c.AddRangeAsync(It.IsAny<IReadOnlyCollection<AgentSecurityChange>>()), Times.Never);
    }

    [Fact]
    public async Task Update_ShouldRefuseAMember() =>
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() =>
            Sut().UpdateAsync(7, new ChatProtectionUpdateInfo { QuestionsPerMinute = 5 }, MemberId));

    [Fact]
    public async Task Guard_ShouldUseTheAgentQuestionsPerMinute()
    {
        var agent = new Agent { AgentId = 7, PlanKey = "pro", AiMode = AiMode.Own, QuestionsPerMinute = 2 };
        var guard = _f.Guard();
        await guard.CheckAsync(agent, 40, AiUsageChannel.Widget, "oi");
        await guard.CheckAsync(agent, 40, AiUsageChannel.Widget, "oi");

        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() => guard.CheckAsync(agent, 40, AiUsageChannel.Widget, "oi"));
        Assert.Equal(ChatRefusalReason.Rate, ex.Reason);
    }

    [Fact]
    public async Task Guard_ShouldUseTheAgentQuestionsPerSession()
    {
        var agent = new Agent { AgentId = 7, PlanKey = "pro", AiMode = AiMode.Own, QuestionsPerSession = 10 };
        _f.Messages.Setup(m => m.CountUserMessagesAsync(40)).ReturnsAsync(10);

        var ex = await Assert.ThrowsAsync<ChatRefusedException>(() => _f.Guard().CheckAsync(agent, 40, AiUsageChannel.Widget, "oi"));
        Assert.Equal(ChatRefusalReason.SessionTotal, ex.Reason);
    }

    [Fact]
    public void RateLimiter_ShouldApplyANewValueRightAway_AndKeepAgentsApart()
    {
        using var rate = _f.RateLimiter();
        for (var i = 0; i < 3; i++)
            Assert.True(rate.TryStartSession(7, "200.1.2.3", 3));
        Assert.False(rate.TryStartSession(7, "200.1.2.3", 3));

        Assert.True(rate.TryStartSession(7, "200.1.2.3", 20)); // dono aumentou: vale na hora
        Assert.True(rate.TryStartSession(8, "200.1.2.3", 3));  // outro agente nao divide a contagem

        var a = rate.TryOpenConnection(7, "200.1.2.3", 1);
        Assert.NotNull(a);
        Assert.Null(rate.TryOpenConnection(7, "200.1.2.3", 1));
        Assert.NotNull(rate.TryOpenConnection(8, "200.1.2.3", 1)); // conexoes por agente
    }
}
