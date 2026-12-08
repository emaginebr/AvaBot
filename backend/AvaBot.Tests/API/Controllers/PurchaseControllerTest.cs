using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;
using AvaBot.API.Controllers;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Controllers;

/// <summary>Feature 031: historico de compras por agente e pela conta.</summary>
public class PurchaseControllerTest
{
    private const long UserId = 7;
    private const long AgentId = 12;
    private const long OtherAgentId = 13;
    private const long ForeignAgentId = 99;

    private readonly Mock<IAgentPurchaseRepository<AgentPurchase>> _purchasesMock = new();
    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly PurchaseController _sut;

    private static readonly Agent Ava = new() { AgentId = AgentId, Name = "Ava", OwnerUserId = UserId };
    private static readonly Agent Vendas = new() { AgentId = OtherAgentId, Name = "Vendas", OwnerUserId = 8 };

    public PurchaseControllerTest()
    {
        _sut = new PurchaseController(new AgentPurchaseService(_purchasesMock.Object, _agentsMock.Object)).WithUser(UserId);
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, UserId)).ReturnsAsync(Ava);
        _agentsMock.Setup(r => r.GetByIdAsync(ForeignAgentId, UserId)).ReturnsAsync((Agent?)null);
        _agentsMock.Setup(r => r.GetAllByMemberAsync(UserId)).ReturnsAsync(new List<Agent> { Ava, Vendas });
    }

    private static AgentPurchase Upgrade(Agent agent) => new()
    {
        AgentPurchaseId = 2,
        AgentId = agent.AgentId,
        Agent = agent,
        Type = PurchaseType.Upgrade,
        FromPlanName = "Basic",
        ToPlanName = "Business",
        BillingCycle = BillingCycle.Monthly,
        Amount = 990m,
        User = new User { UserId = UserId, Name = "Rodrigo" },
        CreatedAt = new DateTime(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc)
    };

    // ---------- GET agents/{id}/purchases ----------

    [Fact]
    public async Task ListByAgent_ShouldReturnOk_WithTheItems()
    {
        _purchasesMock.Setup(r => r.ListByAgentAsync(AgentId, 1, 20))
            .ReturnsAsync((new List<AgentPurchase> { Upgrade(Ava) }, 1));

        var result = await _sut.ListByAgent(AgentId);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<Result<AgentPurchaseListInfo>>(ok.Value);
        Assert.True(body.Sucesso);
        Assert.Equal(1, body.Dados!.Total);
        Assert.Equal(1, body.Dados.Page);
        Assert.Equal(20, body.Dados.PageSize);
        var item = Assert.Single(body.Dados.Items);
        Assert.Equal("upgrade", item.Type);
        Assert.Equal("Ava", item.AgentName);
        Assert.Equal(990m, item.Amount);
        Assert.Equal("not_charged", item.PaymentStatus);
        Assert.Equal("Rodrigo", item.CreatedBy);
    }

    [Fact]
    public async Task ListByAgent_ShouldReturnNotFound_WhenTheUserIsNotAMember()
    {
        var result = await _sut.ListByAgent(ForeignAgentId);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        var body = Assert.IsType<Result<object>>(notFound.Value);
        Assert.False(body.Sucesso);
        Assert.Equal("Agente nao encontrado", body.Mensagem);
        _purchasesMock.Verify(r => r.ListByAgentAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Theory]
    [InlineData(3, 10, 3, 10)]
    [InlineData(0, 0, 1, 20)]
    [InlineData(2, 500, 2, 50)]
    public async Task ListByAgent_ShouldPassTheSanitizedPaging(int page, int pageSize, int expectedPage, int expectedSize)
    {
        _purchasesMock.Setup(r => r.ListByAgentAsync(AgentId, It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync((new List<AgentPurchase>(), 0));

        var result = await _sut.ListByAgent(AgentId, page, pageSize);

        var body = Assert.IsType<Result<AgentPurchaseListInfo>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(expectedPage, body.Dados!.Page);
        Assert.Equal(expectedSize, body.Dados.PageSize);
        _purchasesMock.Verify(r => r.ListByAgentAsync(AgentId, expectedPage, expectedSize), Times.Once);
    }

    [Fact]
    public async Task ListByAgent_ShouldReturn500_WhenTheRepositoryFails()
    {
        _purchasesMock.Setup(r => r.ListByAgentAsync(AgentId, It.IsAny<int>(), It.IsAny<int>()))
            .ThrowsAsync(new TimeoutException("banco fora"));

        var result = await _sut.ListByAgent(AgentId);

        var error = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, error.StatusCode);
        Assert.Equal("Erro ao listar as compras.", Assert.IsType<Result<object>>(error.Value).Mensagem);
    }

    // ---------- GET me/purchases ----------

    [Fact]
    public async Task ListMine_ShouldReturnTheCompanyWideList_ForAllMemberAgents()
    {
        _purchasesMock.Setup(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), 1, 20))
            .ReturnsAsync((new List<AgentPurchase> { Upgrade(Vendas), Upgrade(Ava) }, 2));

        var result = await _sut.ListMine(null);

        var body = Assert.IsType<Result<AgentPurchaseListInfo>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.True(body.Sucesso);
        Assert.Equal(2, body.Dados!.Total);
        Assert.Equal(new[] { "Vendas", "Ava" }, body.Dados.Items.Select(i => i.AgentName));
        _purchasesMock.Verify(r => r.ListByAgentsAsync(
            It.Is<IReadOnlyCollection<long>>(i => i.Count == 2 && i.Contains(AgentId) && i.Contains(OtherAgentId)), 1, 20), Times.Once);
    }

    [Fact]
    public async Task ListMine_ShouldFilterByAMemberAgent()
    {
        _purchasesMock.Setup(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync((new List<AgentPurchase> { Upgrade(Vendas) }, 1));

        var result = await _sut.ListMine(OtherAgentId, 2, 5);

        var body = Assert.IsType<Result<AgentPurchaseListInfo>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(2, body.Dados!.Page);
        Assert.Equal(5, body.Dados.PageSize);
        _purchasesMock.Verify(r => r.ListByAgentsAsync(
            It.Is<IReadOnlyCollection<long>>(i => i.Count == 1 && i.Contains(OtherAgentId)), 2, 5), Times.Once);
    }

    [Fact]
    public async Task ListMine_ShouldReturnAnEmptyOk_ForAnotherUsersAgent()
    {
        var result = await _sut.ListMine(ForeignAgentId);

        var body = Assert.IsType<Result<AgentPurchaseListInfo>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.True(body.Sucesso);
        Assert.Empty(body.Dados!.Items);
        Assert.Equal(0, body.Dados.Total);
        _purchasesMock.Verify(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ListMine_ShouldSanitizeThePaging()
    {
        _purchasesMock.Setup(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync((new List<AgentPurchase>(), 0));

        var result = await _sut.ListMine(null, -1, 51);

        var body = Assert.IsType<Result<AgentPurchaseListInfo>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(1, body.Dados!.Page);
        Assert.Equal(50, body.Dados.PageSize);
    }
}
