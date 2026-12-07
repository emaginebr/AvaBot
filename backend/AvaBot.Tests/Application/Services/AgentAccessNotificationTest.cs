using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services;

/// <summary>Feature 025: avisos de suspensao, reativacao, remocao e saida de membros.</summary>
public class AgentAccessNotificationTest
{
    private const long AgentId = 12;
    private const long OwnerId = 7;
    private const long MemberId = 8;

    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly Mock<IAgentMemberRepository<AgentMember>> _members = new();
    private readonly Mock<IEmailNotificationService> _emails = new();
    private readonly Agent _agent = new() { AgentId = AgentId, OwnerUserId = OwnerId, Name = "Suporte", Status = 1 };

    public AgentAccessNotificationTest()
    {
        _agents.Setup(a => a.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(_agent);
        _agents.Setup(a => a.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(_agent);
        _agents.Setup(a => a.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);
        _members.Setup(m => m.RemoveAsync(AgentId, It.IsAny<long>())).ReturnsAsync(true);
    }

    private AgentService AgentService()
    {
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<AgentProfile>();
        var mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();
        return new AgentService(_agents.Object, Mock.Of<ISecretProtector>(), mapper, _emails.Object,
            Microsoft.Extensions.Options.Options.Create(new AvaBot.DTO.Settings.AvaBotModelsSettings()), AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), Mock.Of<AvaBot.Infra.Interfaces.Repository.IAgentPlanChangeRepository<AvaBot.Domain.Models.AgentPlanChange>>());
    }

    private AgentMemberService MemberService() =>
        new(_agents.Object, _members.Object, _emails.Object, NullLogger<AgentMemberService>.Instance);

    [Fact]
    public async Task Suspend_ShouldNotifyMembers_WhenStatusChanges()
    {
        var agent = await AgentService().SetActiveAsync(AgentId, false, OwnerId);

        Assert.Equal(0, agent.Status);
        _emails.Verify(e => e.NotifyAgentStatusChangedAsync(_agent, OwnerId, false, It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task Reactivate_ShouldNotifyMembers_WhenStatusChanges()
    {
        _agent.Status = 0;

        await AgentService().SetActiveAsync(AgentId, true, OwnerId);

        _emails.Verify(e => e.NotifyAgentStatusChangedAsync(_agent, OwnerId, true, It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task SetActive_ShouldNotNotify_WhenStatusDoesNotChange()
    {
        await AgentService().SetActiveAsync(AgentId, true, OwnerId);

        _emails.Verify(e => e.NotifyAgentStatusChangedAsync(It.IsAny<Agent>(), It.IsAny<long>(), It.IsAny<bool>(), It.IsAny<DateTime>()),
            Times.Never);
    }

    [Fact]
    public async Task SetActive_ShouldNotNotify_WhenCallerIsNotOwner()
    {
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => AgentService().SetActiveAsync(AgentId, false, MemberId));

        _emails.Verify(e => e.NotifyAgentStatusChangedAsync(It.IsAny<Agent>(), It.IsAny<long>(), It.IsAny<bool>(), It.IsAny<DateTime>()),
            Times.Never);
    }

    [Fact]
    public async Task RemoveMember_ShouldNotifyRemovedMember()
    {
        await MemberService().RemoveAsync(AgentId, MemberId, OwnerId);

        _emails.Verify(e => e.NotifyMemberRemovedAsync(_agent, MemberId, OwnerId), Times.Once);
    }

    [Fact]
    public async Task RemoveMember_ShouldNotNotify_WhenMemberDoesNotExist()
    {
        _members.Setup(m => m.RemoveAsync(AgentId, 99)).ReturnsAsync(false);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => MemberService().RemoveAsync(AgentId, 99, OwnerId));

        _emails.Verify(e => e.NotifyMemberRemovedAsync(It.IsAny<Agent>(), It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Leave_ShouldNotifyOwner()
    {
        await MemberService().LeaveAsync(AgentId, MemberId);

        _emails.Verify(e => e.NotifyMemberLeftAsync(_agent, MemberId), Times.Once);
    }
}
