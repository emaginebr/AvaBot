using AvaBot.Application.Services.Email;
using Xunit;
using Moq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using AvaBot.API.Controllers;
using AvaBot.API.Validators;
using AvaBot.Application.Services;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Controllers;

public class AgentMemberControllerTest
{
    private const long AgentId = 10;
    private const long OwnerId = 7;
    private const long MemberId = 8;

    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly Mock<IAgentMemberRepository<AgentMember>> _members = new();
    private readonly Mock<IAgentInviteRepository<AgentInvite>> _invites = new();
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IEmailNotificationService> _emails = new();
    private readonly AgentMemberService _memberService;
    private readonly AgentInviteService _inviteService;

    public AgentMemberControllerTest()
    {
        var agent = new Agent { AgentId = AgentId, OwnerUserId = OwnerId };
        _agents.Setup(a => a.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(agent);
        _agents.Setup(a => a.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(agent);
        _members.Setup(m => m.RemoveAsync(AgentId, It.IsAny<long>())).ReturnsAsync(true);
        _invites.Setup(i => i.AddAsync(It.IsAny<AgentInvite>())).ReturnsAsync((AgentInvite i) => { i.AgentInviteId = 1; return i; });
        var protector = new Mock<ISecretProtector>();
        protector.Setup(p => p.Protect(It.IsAny<string>())).Returns((string s) => "enc:" + s);
        _memberService = new AgentMemberService(_agents.Object, _members.Object, Mock.Of<IEmailNotificationService>(), NullLogger<AgentMemberService>.Instance);
        _inviteService = new AgentInviteService(_agents.Object, _members.Object, _invites.Object, _users.Object,
            protector.Object, _emails.Object, NullLogger<AgentInviteService>.Instance);
    }

    private AgentMemberController Sut(long userId) =>
        new AgentMemberController(_memberService, _inviteService, new AgentInviteInsertInfoValidator()).WithUser(userId);

    [Fact]
    public async Task ListMembers_ShouldMarkOwnerFirst()
    {
        _members.Setup(m => m.ListByAgentAsync(AgentId)).ReturnsAsync(new List<AgentMember>
        {
            new() { AgentId = AgentId, UserId = MemberId, User = new User { Name = "Bia", Email = "bia@x.com" } },
            new() { AgentId = AgentId, UserId = OwnerId, User = new User { Name = "Ana", Email = "ana@x.com" } }
        });

        var result = await Sut(MemberId).ListMembers(AgentId);

        var response = Assert.IsType<Result<List<AgentMemberInfo>>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.True(response.Dados![0].IsOwner);
        Assert.Equal("Ana", response.Dados[0].Name);
        Assert.False(response.Dados[1].IsOwner);
    }

    [Fact]
    public async Task ListMembers_ShouldReturnNotFound_ForNonMember()
    {
        Assert.IsType<NotFoundObjectResult>(await Sut(999).ListMembers(AgentId));
    }

    [Fact]
    public async Task RemoveMember_ShouldReturnForbidden_WhenCallerIsNotOwner()
    {
        var result = await Sut(MemberId).RemoveMember(AgentId, OwnerId);

        Assert.Equal(403, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task RemoveMember_ShouldReturnBadRequest_WhenRemovingOwner()
    {
        Assert.IsType<BadRequestObjectResult>(await Sut(OwnerId).RemoveMember(AgentId, OwnerId));
    }

    [Fact]
    public async Task RemoveMember_ShouldReturnOk_WhenOwnerRemovesMember()
    {
        Assert.IsType<OkObjectResult>(await Sut(OwnerId).RemoveMember(AgentId, MemberId));
    }

    [Fact]
    public async Task Leave_ShouldReturnBadRequest_ForOwner_AndOk_ForMember()
    {
        Assert.IsType<BadRequestObjectResult>(await Sut(OwnerId).Leave(AgentId));
        Assert.IsType<OkObjectResult>(await Sut(MemberId).Leave(AgentId));
    }

    [Fact]
    public async Task CreateInvite_ShouldReturnCreated_WithToken()
    {
        var result = await Sut(MemberId).CreateInvite(AgentId, new AgentInviteInsertInfo { Email = "nova@x.com" });

        var created = Assert.IsType<CreatedResult>(result);
        var response = Assert.IsType<Result<AgentInviteInfo>>(created.Value);
        Assert.StartsWith("avabot_inv_", response.Dados!.Token);
        Assert.Equal("nova@x.com", response.Dados.Email);
    }

    [Fact]
    public async Task CreateInvite_ShouldReturnBadRequest_ForInvalidEmail()
    {
        Assert.IsType<BadRequestObjectResult>(await Sut(MemberId).CreateInvite(AgentId, new AgentInviteInsertInfo { Email = "nao-e-email" }));
    }

    [Fact]
    public async Task CreateInvite_ShouldReturnNotFound_ForNonMember()
    {
        Assert.IsType<NotFoundObjectResult>(await Sut(999).CreateInvite(AgentId, new AgentInviteInsertInfo { Email = "nova@x.com" }));
    }

    // ---- Feature 025: emailStatus do convite ----

    private void ArrangeEmail(EmailSendOutcome outcome) =>
        _emails.Setup(e => e.SendAgentInviteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);

    [Theory]
    [InlineData(EmailSendOutcome.Sent, "sent", "Convite criado e enviado por email para nova@x.com")]
    [InlineData(EmailSendOutcome.Failed, "failed", "Convite criado, mas o email não pôde ser enviado. Copie o link e envie para a pessoa")]
    [InlineData(EmailSendOutcome.Disabled, "disabled", "Convite criado, mas o email não pôde ser enviado. Copie o link e envie para a pessoa")]
    public async Task CreateInvite_ShouldReturnEmailStatus_AndKeepCreated(EmailSendOutcome outcome, string status, string message)
    {
        ArrangeEmail(outcome);

        var result = await Sut(MemberId).CreateInvite(AgentId, new AgentInviteInsertInfo { Email = "nova@x.com" });

        var created = Assert.IsType<CreatedResult>(result);
        var response = Assert.IsType<Result<AgentInviteInfo>>(created.Value);
        Assert.Equal(status, response.Dados!.EmailStatus);
        Assert.Equal(message, response.Mensagem);
        Assert.StartsWith("avabot_inv_", response.Dados.Token);
    }

    [Theory]
    [InlineData(EmailSendOutcome.Sent, "Já havia um convite pendente: a validade foi renovada e o email foi reenviado")]
    [InlineData(EmailSendOutcome.Failed, "Validade renovada, mas o email não pôde ser enviado. Copie o link e envie para a pessoa")]
    public async Task CreateInvite_ShouldReturnOk_WhenRenewing(EmailSendOutcome outcome, string message)
    {
        ArrangeEmail(outcome);
        var token = AgentInvite.GenerateToken();
        _invites.Setup(i => i.GetPendingAsync(AgentId, "nova@x.com")).ReturnsAsync(new AgentInvite
        {
            AgentInviteId = 3,
            AgentId = AgentId,
            Email = "nova@x.com",
            TokenHash = AgentInvite.ComputeHash(token),
            TokenEncrypted = "enc:" + token,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        });
        var protector = new Mock<ISecretProtector>();
        protector.Setup(p => p.Unprotect(It.IsAny<string>())).Returns((string s) => s["enc:".Length..]);
        var inviteService = new AgentInviteService(_agents.Object, _members.Object, _invites.Object, _users.Object,
            protector.Object, _emails.Object, NullLogger<AgentInviteService>.Instance);
        var sut = new AgentMemberController(_memberService, inviteService, new AgentInviteInsertInfoValidator()).WithUser(MemberId);

        var result = await sut.CreateInvite(AgentId, new AgentInviteInsertInfo { Email = "nova@x.com" });

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<AgentInviteInfo>>(ok.Value);
        Assert.Equal(message, response.Mensagem);
        Assert.Equal(token, response.Dados!.Token);
    }

    [Fact]
    public async Task ListInvites_ShouldReturnNullEmailStatus()
    {
        _invites.Setup(i => i.ListPendingByAgentAsync(AgentId, It.IsAny<DateTime>())).ReturnsAsync(new List<AgentInvite>
        {
            new() { AgentInviteId = 4, AgentId = AgentId, Email = "b@x.com", TokenEncrypted = "enc:tok", ExpiresAt = DateTime.UtcNow.AddDays(3) }
        });

        var result = await Sut(MemberId).ListInvites(AgentId);

        var ok = Assert.IsType<OkObjectResult>(result);
        var invite = Assert.Single(Assert.IsType<Result<List<AgentInviteInfo>>>(ok.Value).Dados!);
        Assert.Null(invite.EmailStatus);
    }
}
