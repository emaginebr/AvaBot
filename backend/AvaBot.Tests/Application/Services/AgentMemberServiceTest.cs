using AvaBot.Application.Services.Email;
using Xunit;
using Moq;
using Microsoft.Extensions.Logging.Abstractions;
using AvaBot.Application.Services;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services;

public class AgentMemberServiceTest
{
    private const long AgentId = 10;
    private const long OwnerId = 7;
    private const long MemberId = 8;

    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly Mock<IAgentMemberRepository<AgentMember>> _members = new();
    private readonly AgentMemberService _sut;

    public AgentMemberServiceTest()
    {
        var agent = new Agent { AgentId = AgentId, OwnerUserId = OwnerId };
        _agents.Setup(a => a.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(agent);
        _agents.Setup(a => a.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(agent);
        _members.Setup(m => m.RemoveAsync(AgentId, It.IsAny<long>())).ReturnsAsync(true);
        _sut = new AgentMemberService(_agents.Object, _members.Object, Mock.Of<IEmailNotificationService>(), NullLogger<AgentMemberService>.Instance);
    }

    [Fact]
    public async Task List_ShouldReturnMembers_ForAnyMember()
    {
        _members.Setup(m => m.ListByAgentAsync(AgentId)).ReturnsAsync(new List<AgentMember>
        {
            new() { AgentId = AgentId, UserId = OwnerId },
            new() { AgentId = AgentId, UserId = MemberId }
        });

        var (_, members) = await _sut.ListAsync(AgentId, MemberId);

        Assert.Equal(2, members.Count);
    }

    [Fact]
    public async Task List_ShouldReturnNotFound_ForNonMember()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.ListAsync(AgentId, 999));
    }

    [Fact]
    public async Task Remove_ShouldRemoveMember_WhenCallerIsOwner()
    {
        await _sut.RemoveAsync(AgentId, MemberId, OwnerId);

        _members.Verify(m => m.RemoveAsync(AgentId, MemberId), Times.Once);
    }

    [Fact]
    public async Task Remove_ShouldRefuse_WhenCallerIsNotOwner()
    {
        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.RemoveAsync(AgentId, OwnerId, MemberId));
        Assert.Equal(AgentOwnerRequiredException.RemoveMemberMessage, ex.Message);
        _members.Verify(m => m.RemoveAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Remove_ShouldRefuse_RemovingTheOwner()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.RemoveAsync(AgentId, OwnerId, OwnerId));
        Assert.Equal(AgentMemberService.OwnerCannotBeRemovedMessage, ex.Message);
    }

    [Fact]
    public async Task Remove_ShouldReturnNotFound_WhenUserIsNotMember()
    {
        _members.Setup(m => m.RemoveAsync(AgentId, 555)).ReturnsAsync(false);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.RemoveAsync(AgentId, 555, OwnerId));
    }

    [Fact]
    public async Task Leave_ShouldRemoveCaller_WhenNotOwner()
    {
        await _sut.LeaveAsync(AgentId, MemberId);

        _members.Verify(m => m.RemoveAsync(AgentId, MemberId), Times.Once);
    }

    [Fact]
    public async Task Leave_ShouldRefuse_ForOwner()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.LeaveAsync(AgentId, OwnerId));
        Assert.Equal(AgentMemberService.OwnerCannotLeaveMessage, ex.Message);
    }
}
