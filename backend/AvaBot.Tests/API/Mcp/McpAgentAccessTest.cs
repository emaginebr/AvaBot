using Moq;
using Xunit;
using AvaBot.API.Mcp;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.API.Mcp;

/// <summary>Resolucao do agente nas ferramentas MCP com a checagem do plano (feature 028, research R4).</summary>
public class McpAgentAccessTest
{
    private const long UserId = McpTestContext.UserId;
    private readonly Mock<IAgentRepository<Agent>> _repoMock = new();
    private readonly McpCaller _caller = new(UserId, McpTestContext.KeyId, "Claude");
    private readonly McpAgentAccess _sut;

    public McpAgentAccessTest()
    {
        _sut = ControllerTestHelpers.McpAccess(_repoMock.Object);
    }

    private Agent Arrange(string planKey, long id = 12)
    {
        var agent = new Agent { AgentId = id, OwnerUserId = UserId, Name = "Loja", Slug = "loja", Status = 1, PlanKey = planKey };
        _repoMock.Setup(r => r.GetByIdAsync(id, UserId)).ReturnsAsync(agent);
        return agent;
    }

    [Fact]
    public async Task ResolveAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _repoMock.Setup(r => r.GetByIdAsync(12, UserId)).ReturnsAsync((Agent?)null);

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.ResolveAsync(12, _caller));

        Assert.Equal("Agente nao encontrado", ex.Message);
    }

    [Theory]
    [InlineData(PlanKeys.Business)]
    [InlineData(PlanKeys.BusinessBI)]
    [InlineData(PlanKeys.Max)]
    public async Task ResolveAsync_ShouldReturnTheAgent_WhenThePlanIncludesMcp(string planKey)
    {
        var agent = Arrange(planKey);

        Assert.Same(agent, await _sut.ResolveAsync(12, _caller));
    }

    [Theory]
    [InlineData(PlanKeys.Free, "Gratuito")]
    [InlineData(PlanKeys.Basic, "Basic")]
    [InlineData(PlanKeys.Pro, "Pro")]
    public async Task ResolveAsync_ShouldRefuseWithThePlanMessage_WhenThePlanHasNoMcp(string planKey, string planName)
    {
        Arrange(planKey);

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.ResolveAsync(12, _caller));

        Assert.Equal(PlanFeature.Mcp, ex.Feature);
        Assert.Equal($"O plano {planName} não inclui o MCP. Disponível a partir do plano Business.", ex.Message);
    }

    [Fact]
    public async Task ResolveAsync_ShouldCheckMcpBeforeTheSecondFeature()
    {
        Arrange(PlanKeys.Basic);

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.ResolveAsync(12, _caller, PlanFeature.PowerBI));

        Assert.Equal(PlanFeature.Mcp, ex.Feature);
    }

    [Fact]
    public async Task ResolveAsync_ShouldRefuseTheSecondFeature_WhenThePlanHasMcpButNotTheFeature()
    {
        Arrange(PlanKeys.Business);

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.ResolveAsync(12, _caller, PlanFeature.PowerBI));

        Assert.Equal(PlanFeature.PowerBI, ex.Feature);
        Assert.Equal("O plano Business não inclui o Power BI. Disponível a partir do plano Business + BI.", ex.Message);
    }

    [Theory]
    [InlineData(PlanFeature.Telegram)]
    [InlineData(PlanFeature.Whatsapp)]
    [InlineData(PlanFeature.Mcp)]
    public async Task ResolveAsync_ShouldAcceptTheSecondFeature_WhenThePlanIncludesIt(PlanFeature feature)
    {
        var agent = Arrange(PlanKeys.Business);

        Assert.Same(agent, await _sut.ResolveAsync(12, _caller, feature));
    }

    [Fact]
    public async Task EnsureIfAccessibleAsync_ShouldDoNothing_WhenThereIsNoAgent()
    {
        await _sut.EnsureIfAccessibleAsync(null, _caller);

        _repoMock.Verify(r => r.GetByIdAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task EnsureIfAccessibleAsync_ShouldNotThrow_WhenTheAgentIsNotAccessible()
    {
        _repoMock.Setup(r => r.GetByIdAsync(12, UserId)).ReturnsAsync((Agent?)null);

        Assert.Null(await Record.ExceptionAsync(() => _sut.EnsureIfAccessibleAsync(12, _caller)));
    }

    [Fact]
    public async Task EnsureIfAccessibleAsync_ShouldRefuse_WhenTheAccessibleAgentHasNoMcp()
    {
        Arrange(PlanKeys.Pro);

        await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.EnsureIfAccessibleAsync(12, _caller));
    }

    [Fact]
    public async Task EnsureIfAccessibleAsync_ShouldPass_WhenTheAccessibleAgentHasMcp()
    {
        Arrange(PlanKeys.Max);

        Assert.Null(await Record.ExceptionAsync(() => _sut.EnsureIfAccessibleAsync(12, _caller)));
    }
}
