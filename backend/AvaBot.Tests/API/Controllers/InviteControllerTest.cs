using AvaBot.Application.Services.Email;
using Xunit;
using Moq;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using AvaBot.API.Controllers;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Controllers;

public class InviteControllerTest
{
    private const long AgentId = 10;
    private const long InviteeId = 8;

    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly Mock<IAgentInviteRepository<AgentInvite>> _invites = new();
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly InviteController _sut;
    private readonly string _token = AgentInvite.GenerateToken();

    public InviteControllerTest()
    {
        var agent = new Agent { AgentId = AgentId, Name = "Vendas", Slug = "vendas", OwnerUserId = 7 };
        var invite = new AgentInvite
        {
            AgentId = AgentId,
            Agent = agent,
            Email = "ana@x.com",
            InvitedByUserId = 7,
            InvitedBy = new User { Name = "Rodrigo" },
            TokenHash = AgentInvite.ComputeHash(_token),
            TokenEncrypted = "enc",
            Status = AgentInviteStatus.Pending,
            ExpiresAt = DateTime.UtcNow.AddDays(3)
        };
        _invites.Setup(i => i.GetByTokenHashAsync(invite.TokenHash)).ReturnsAsync(invite);
        _agents.Setup(a => a.GetByIdAsync(AgentId, InviteeId)).ReturnsAsync(agent);

        var expr = new MapperConfigurationExpression();
        expr.AddProfile<AgentProfile>();
        var mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();
        var service = new AgentInviteService(_agents.Object, new Mock<IAgentMemberRepository<AgentMember>>().Object,
            _invites.Object, _users.Object, new Mock<ISecretProtector>().Object, Mock.Of<IEmailNotificationService>(), NullLogger<AgentInviteService>.Instance);
        _sut = new InviteController(service, mapper, ControllerTestHelpers.AiConfigService(_agents.Object), ControllerTestHelpers.ImageService(_agents.Object)).WithUser(InviteeId);
    }

    [Fact]
    public async Task Preview_ShouldReturnAgentAndInviter_WhenValid()
    {
        var result = await _sut.Preview(_token);

        var response = Assert.IsType<Result<InvitePreviewInfo>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal("Vendas", response.Dados!.AgentName);
        Assert.Equal("Rodrigo", response.Dados.InvitedByName);
        Assert.Equal("ana@x.com", response.Dados.Email);
    }

    [Fact]
    public async Task Preview_ShouldReturnGenericNotFound_ForUnknownToken()
    {
        var result = Assert.IsType<NotFoundObjectResult>(await _sut.Preview(AgentInvite.GenerateToken()));
        Assert.Equal(AgentInviteService.InvalidInviteMessage, Assert.IsType<Result<object>>(result.Value).Mensagem);
    }

    [Fact]
    public async Task Accept_ShouldReturnAgent_WhenEmailMatches()
    {
        _users.Setup(u => u.GetByIdAsync(InviteeId)).ReturnsAsync(new User { UserId = InviteeId, Email = "ana@x.com", Status = 1 });

        var result = await _sut.Accept(_token);

        var response = Assert.IsType<Result<AgentInfo>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal("vendas", response.Dados!.Slug);
        Assert.False(response.Dados.IsOwner);
    }

    [Fact]
    public async Task Accept_ShouldReturnForbidden_WhenEmailDiffers()
    {
        _users.Setup(u => u.GetByIdAsync(InviteeId)).ReturnsAsync(new User { UserId = InviteeId, Email = "bia@x.com", Status = 1 });

        Assert.Equal(403, Assert.IsType<ObjectResult>(await _sut.Accept(_token)).StatusCode);
    }
}
