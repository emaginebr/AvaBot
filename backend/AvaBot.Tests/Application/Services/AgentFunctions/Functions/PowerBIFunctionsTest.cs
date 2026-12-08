using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions.Functions;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>Power BI do agente (antes PowerBIToolsTest): nunca le nem devolve Directory ID, App ID ou segredo.</summary>
public class PowerBIFunctionsTest
{
    private const long AgentId = AgentFunctionTestContext.AgentId;
    private readonly AgentFunctionTestContext _ctx = new();
    private readonly Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>> _configRepoMock = new();
    private readonly Mock<IPowerBIDatasetRepository<PowerBIDataset>> _datasetRepoMock = new();
    private readonly Mock<IPowerBIClient> _clientMock = new();
    private readonly Agent _agent;

    public PowerBIFunctionsTest()
    {
        var protectorMock = new Mock<ISecretProtector>();
        protectorMock.Setup(p => p.Unprotect(It.IsAny<string>())).Returns("plain-secret");

        _ctx.Services.AddSingleton(new PowerBIService(_ctx.Agents.Object, _configRepoMock.Object, _datasetRepoMock.Object,
            new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>().Object, _clientMock.Object, protectorMock.Object,
            new PowerBISchemaBuilder(_clientMock.Object), NullLogger<PowerBIService>.Instance, ControllerTestHelpers.PlanPolicy()));

        var agent = AgentFunctionTestContext.NewAgent();
        agent.Name = "Vendas";
        agent.Slug = "vendas";
        agent.PowerBIEnabled = false;
        _agent = _ctx.Arrange(agent);
        _datasetRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync(new List<PowerBIDataset>());
    }

    private static AgentPowerBIConfig ConfigWithSecret() => new()
    {
        AgentPowerBIConfigId = 5,
        AgentId = AgentId,
        TenantId = "11111111-1111-1111-1111-111111111111",
        ClientId = "22222222-2222-2222-2222-222222222222",
        ClientSecretEncrypted = "cipher:segredo",
        ClientSecretHint = "redo",
        LastTestAt = DateTime.UtcNow,
        LastTestSuccess = true,
        LastTestMessage = "ok"
    };

    [Fact]
    public async Task ObterPowerBI_ShouldReturnIndicatorsOnly_WithoutTenantClientOrSecret()
    {
        _configRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync(ConfigWithSecret());

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_powerbi"));

        Assert.Contains("\"credentialConfigured\":true", json);
        Assert.Contains("\"lastTestSuccess\":true", json);
        Assert.DoesNotContain("11111111", json);
        Assert.DoesNotContain("22222222", json);
        Assert.DoesNotContain("redo", json);
        Assert.DoesNotContain("tenantId", json);
        Assert.DoesNotContain("clientId", json);
        Assert.DoesNotContain("clientSecret", json);
    }

    [Fact]
    public async Task ObterPowerBI_ShouldSayCredentialNotConfigured_WhenThereIsNoConfig()
    {
        _configRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync((AgentPowerBIConfig?)null);

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_powerbi"));

        Assert.Contains("\"credentialConfigured\":false", json);
    }

    [Fact]
    public async Task DefinirPowerBIAtivo_ShouldGuideTheUser_WhenEnablingWithoutCredential()
    {
        _configRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync((AgentPowerBIConfig?)null);

        var result = await _ctx.RunAsync("definir_powerbi_ativo", new { enabled = true });

        Assert.Equal(PowerBIFunctions.MissingCredentialMessage("Vendas"), AgentFunctionTestContext.Error(result));
        Assert.False(_agent.PowerBIEnabled);
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task ListarWorkspacesPowerBI_ShouldNotCallMicrosoft_WithoutCredential()
    {
        _configRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync((AgentPowerBIConfig?)null);

        var result = await _ctx.RunAsync("listar_workspaces_powerbi");

        Assert.Contains("ainda nao tem credencial", AgentFunctionTestContext.Error(result));
        _clientMock.Verify(c => c.ListWorkspacesWithDatasetsAsync(It.IsAny<PowerBICredentials>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarDatasetPowerBI_ShouldPreserveWorkspaceAndDatasetIds()
    {
        var dataset = new PowerBIDataset
        {
            PowerBIDatasetId = 7, AgentId = AgentId, WorkspaceId = "ws-1", DatasetId = "ds-1",
            Name = "Faturamento", Description = "antiga", ToolKey = "faturamento", SchemaStatus = PowerBISchemaStatus.NotGenerated
        };
        _datasetRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync(new List<PowerBIDataset> { dataset });
        _datasetRepoMock.Setup(r => r.GetByIdAsync(AgentId, 7)).ReturnsAsync(dataset);
        _datasetRepoMock.Setup(r => r.ToolKeyExistsAsync(AgentId, It.IsAny<string>(), 7)).ReturnsAsync(false);
        _datasetRepoMock.Setup(r => r.UpdateAsync(It.IsAny<PowerBIDataset>())).ReturnsAsync((PowerBIDataset d) => d);

        var result = await _ctx.RunAsync("atualizar_dataset_powerbi", new { powerBIDatasetId = 7, description = "nova descricao" });

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal("ws-1", dataset.WorkspaceId);
        Assert.Equal("ds-1", dataset.DatasetId);
        Assert.Equal("Faturamento", dataset.Name);
        Assert.Equal("nova descricao", dataset.Description);
    }

    [Fact]
    public async Task AtualizarDatasetPowerBI_ShouldAnswerNotFound_ForADatasetOutsideTheAgent()
    {
        var result = await _ctx.RunAsync("atualizar_dataset_powerbi", new { powerBIDatasetId = 77, name = "x" });

        Assert.Equal(PowerBIFunctions.DatasetNotFoundMessage, AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task VincularDatasetPowerBI_ShouldReturnTheValidatorMessage_WhenTheNameIsEmpty()
    {
        var result = await _ctx.RunAsync("vincular_dataset_powerbi", new { workspaceId = "ws", datasetId = "ds", name = " " });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
        _datasetRepoMock.Verify(r => r.CreateAsync(It.IsAny<PowerBIDataset>()), Times.Never);
    }

    [Fact]
    public async Task ObterPowerBI_ShouldAnswerNotFound_WhenTheAgentIsNotAccessible()
    {
        var result = await _ctx.RunAsync("obter_powerbi", agentId: 99);

        Assert.Equal("Agente nao encontrado", AgentFunctionTestContext.Error(result));
    }

    // ---------- Plano (feature 028): MCP e Power BI ----------

    [Fact]
    public async Task ObterPowerBI_ShouldRefuseWithThePowerBIMessage_WhenThePlanHasMcpButNotPowerBI()
    {
        _agent.PlanKey = PlanKeys.Business;

        var result = await _ctx.RunAsync("obter_powerbi");

        Assert.Equal("O plano Business não inclui o Power BI. Disponível a partir do plano Business + BI.", AgentFunctionTestContext.Error(result));
        Assert.Equal("plan_feature_unavailable", result.ErrorCode);
        _configRepoMock.Verify(r => r.GetByAgentIdAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ObterPowerBI_ShouldRefuseWithTheMcpMessageFirst_WhenThePlanHasNeither()
    {
        _agent.PlanKey = PlanKeys.Basic;

        var result = await _ctx.RunAsync("obter_powerbi");

        Assert.Contains("não inclui o MCP", AgentFunctionTestContext.Error(result));
    }
}
