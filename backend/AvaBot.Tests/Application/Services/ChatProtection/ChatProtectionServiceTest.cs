using Moq;
using Xunit;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Chat;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.ChatProtection;

/// <summary>Feature 040 (US4/US6): membros veem o teto e os bloqueios; so o dono altera; 1 a 100, sem desligar.</summary>
public class ChatProtectionServiceTest
{
    private const long OwnerId = 3;
    private const long MemberId = 9;
    private readonly ChatTestFactory _f = new();
    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly Agent _agent = new() { AgentId = 7, PlanKey = "pro", OwnerUserId = OwnerId };

    public ChatProtectionServiceTest()
    {
        _agents.Setup(a => a.GetByIdAsync(7, OwnerId)).ReturnsAsync(_agent);
        _agents.Setup(a => a.GetByIdAsync(7, MemberId)).ReturnsAsync(_agent);
        _agents.Setup(a => a.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);
    }

    private ChatProtectionService Sut() => new(_agents.Object, _f.DailyCap(), _f.BlockService(), _f.AgentLimits(), _f.Changes.Object);

    [Fact]
    public async Task GetAsync_ShouldShowTheDefaultCap_AndWhoCanEdit()
    {
        var owner = await Sut().GetAsync(7, OwnerId);
        var member = await Sut().GetAsync(7, MemberId);

        Assert.Equal(10, owner.DailyCapPercent);
        Assert.True(owner.IsDefaultCap);
        Assert.Equal(100_000, owner.DailyCapTokens);
        Assert.True(owner.CanEdit);
        Assert.False(member.CanEdit);
    }

    [Fact]
    public async Task UpdateAsync_ShouldSaveThePercent_AndResetToDefaultWithNull()
    {
        var saved = await Sut().UpdateAsync(7, new ChatProtectionUpdateInfo { DailyCapPercent = 25 }, OwnerId);
        Assert.Equal(25, saved.DailyCapPercent);
        Assert.Equal(250_000, saved.DailyCapTokens);

        var reset = await Sut().UpdateAsync(7, new ChatProtectionUpdateInfo { DailyCapPercent = null }, OwnerId);
        Assert.True(reset.IsDefaultCap);
        Assert.Null(_agent.DailyPublicCapPercent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(-5)]
    public async Task UpdateAsync_ShouldRefuse_OutOfRange(int percent) =>
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Sut().UpdateAsync(7, new ChatProtectionUpdateInfo { DailyCapPercent = percent }, OwnerId));

    [Fact]
    public async Task UpdateAsync_ShouldRefuse_AMember()
    {
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() =>
            Sut().UpdateAsync(7, new ChatProtectionUpdateInfo { DailyCapPercent = 50 }, MemberId));

        _agents.Verify(a => a.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task AnyCall_ShouldReturnNotFound_ForAnotherAccountsAgent() =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Sut().GetAsync(7, 999));
}
