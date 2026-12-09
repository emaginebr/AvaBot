using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ModelContextProtocol;
using AvaBot.API.Mcp;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Tests.Application.Services.AgentFunctions;

namespace AvaBot.Tests.API.Mcp;

/// <summary>
/// Adaptador MCP das funcoes do agente (feature 029, T033; antes McpToolRegistrationTest): uma ferramenta por
/// funcao do catalogo do token, com anotacoes, sem agentId, executando com o agente do token e o dono.
/// </summary>
public class AgentFunctionMcpToolTest
{
    private readonly AgentFunctionTestContext _ctx = new();

    public AgentFunctionMcpToolTest()
    {
        _ctx.Services.AddScoped(_ => _ctx.Runner());
    }

    private static List<AgentFunctionMcpTool> Tools() =>
        AgentFunctionCatalog.Default.ForToken().Select(f => new AgentFunctionMcpTool(f)).ToList();

    private AgentFunctionMcpTool Tool(string name) => new(_ctx.Function(name));

    // ---------- Registro (o mesmo de Program.cs) ----------

    [Fact]
    public void Tools_ShouldBeTheTokenCatalog_WithUniqueNames()
    {
        var names = Tools().Select(t => t.ProtocolTool.Name).ToList();

        Assert.Equal(36, names.Count);
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.DoesNotContain("definir_agente_ativo", names);
        Assert.DoesNotContain("listar_agentes", names);
        Assert.DoesNotContain("criar_agente", names);
    }

    [Fact]
    public void WithTools_ShouldRegisterEveryToolInTheMcpServer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMcpServer(o => { o.ServerInstructions = McpServerInstructions.Text; })
            .WithTools(AgentFunctionCatalog.Default.ForToken().Select(f => (ModelContextProtocol.Server.McpServerTool)new AgentFunctionMcpTool(f)));

        using var provider = services.BuildServiceProvider();
        var registered = provider.GetServices<ModelContextProtocol.Server.McpServerTool>().Select(t => t.ProtocolTool.Name).OrderBy(n => n);

        Assert.Equal(AgentFunctionCatalog.Default.ForToken().Select(f => f.Name).OrderBy(n => n), registered);
    }

    [Fact]
    public void EveryTool_ShouldHaveDescription_AndAnInputSchemaWithoutAgentIdOrSecrets()
    {
        foreach (var tool in Tools())
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.ProtocolTool.Description), $"{tool.ProtocolTool.Name} sem descricao");
            Assert.Equal(tool.Function.Title, tool.ProtocolTool.Title);
            var schema = tool.ProtocolTool.InputSchema.GetRawText();
            Assert.Equal("object", tool.ProtocolTool.InputSchema.GetProperty("type").GetString());
            Assert.DoesNotContain("\"agentId\"", schema);
            foreach (var secret in McpSecretGuardFilter.ForbiddenKeys)
                Assert.DoesNotContain($"\"{secret}\"", schema);
        }
    }

    [Fact]
    public void Annotations_ShouldMarkOnlyTheIrreversibleToolsAsDestructive_AndTheReadsAsReadOnly()
    {
        var tools = Tools().ToDictionary(t => t.ProtocolTool.Name);

        var destructive = tools.Values.Where(t => t.ProtocolTool.Annotations?.DestructiveHint == true).Select(t => t.ProtocolTool.Name).OrderBy(n => n);
        Assert.Equal(new[] { "desvincular_dataset_powerbi", "rejeitar_solicitacao_whatsapp", "remover_contato_whatsapp", "remover_documento" }, destructive);

        foreach (var name in new[] { "quem_sou_eu", "obter_agente", "listar_sessoes", "obter_powerbi", "obter_telegram", "listar_documentos",
                     "obter_acesso_whatsapp", "listar_contatos_whatsapp", "listar_solicitacoes_whatsapp" })
        {
            Assert.True(tools[name].ProtocolTool.Annotations?.ReadOnlyHint, $"{name} deveria ser ReadOnly");
            Assert.Null(tools[name].ProtocolTool.Annotations?.DestructiveHint);
        }

        foreach (var name in new[] { "atualizar_agente", "adicionar_documento", "gerar_schema_powerbi" })
        {
            Assert.NotEqual(true, tools[name].ProtocolTool.Annotations?.ReadOnlyHint);
            Assert.Equal(false, tools[name].ProtocolTool.Annotations?.DestructiveHint);
        }

        Assert.All(tools.Values, t => Assert.Equal(false, t.ProtocolTool.Annotations?.OpenWorldHint));
        Assert.True(tools["obter_agente"].ProtocolTool.Annotations?.IdempotentHint);
        Assert.False(tools["adicionar_documento"].ProtocolTool.Annotations?.IdempotentHint);
    }

    [Fact]
    public void ServerInstructions_ShouldSayTheTokenOperatesASingleAgent()
    {
        Assert.Contains("um unico agente", McpServerInstructions.Text);
        Assert.Contains("quem_sou_eu", McpServerInstructions.Text);
        Assert.Contains("credenciais", McpServerInstructions.Text);
        Assert.DoesNotContain("listar_agentes", McpServerInstructions.Text);
    }

    // ---------- Execucao ----------

    [Fact]
    public async Task Invoke_ShouldRunWithTheTokenAgent_AndTheOwnerAsActingUser()
    {
        _ctx.Arrange(PlanKeys.Business);

        var result = await Tool("quem_sou_eu").InvokeAsync(McpTestContext.Context("quem_sou_eu", services: _ctx.Provider));

        Assert.NotEqual(true, result.IsError);
        using var doc = JsonDocument.Parse(McpTestContext.Text(result));
        Assert.Equal(McpTestContext.AgentId, doc.RootElement.GetProperty("agente").GetProperty("id").GetInt64());
        Assert.Equal(McpTestContext.TokenName, doc.RootElement.GetProperty("token").GetProperty("nome").GetString());
        Assert.NotNull(result.StructuredContent);

        var log = Assert.Single(_ctx.WrittenLogs);
        Assert.Equal(AgentFunctionSource.Token, log.Source);
        Assert.Equal(McpTestContext.TokenId, log.AgentMcpTokenId);
        Assert.Null(log.UserId);
        _ctx.Agents.Verify(r => r.GetByIdAsync(McpTestContext.AgentId, AgentFunctionTestContext.OwnerId), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Invoke_ShouldIgnoreAnAgentIdSentInTheArguments()
    {
        _ctx.Arrange();
        var other = AgentFunctionTestContext.NewAgent(agentId: 99);
        other.Slug = "outro";
        _ctx.Arrange(other);

        var result = await Tool("quem_sou_eu").InvokeAsync(
            McpTestContext.Context("quem_sou_eu", McpTestContext.Arguments(("agentId", 99)), services: _ctx.Provider));

        using var doc = JsonDocument.Parse(McpTestContext.Text(result));
        Assert.Equal(McpTestContext.AgentId, doc.RootElement.GetProperty("agente").GetProperty("id").GetInt64());
    }

    [Fact]
    public async Task Invoke_ShouldReturnThePlanMessage_AsAToolError_WhenThePlanHasNoMcp()
    {
        _ctx.Arrange(PlanKeys.Basic);

        var result = await Tool("obter_agente").InvokeAsync(McpTestContext.Context("obter_agente", services: _ctx.Provider));

        Assert.True(result.IsError);
        Assert.Equal("O plano Basic não inclui o MCP. Disponível a partir do plano Business.", McpTestContext.Text(result));
    }

    [Fact]
    public async Task Invoke_ShouldAnswerNotFound_WhenTheTokenAgentNoLongerExists()
    {
        var result = await Tool("obter_agente").InvokeAsync(McpTestContext.Context("obter_agente", services: _ctx.Provider));

        Assert.True(result.IsError);
        Assert.Equal(AgentFunctionRunner.NotFoundMessage, McpTestContext.Text(result));
        Assert.Empty(_ctx.WrittenLogs);
    }

    [Fact]
    public async Task Invoke_ShouldAnswerNotFound_WhenTheAgentHasNoOwner()
    {
        var agent = AgentFunctionTestContext.NewAgent();
        _ctx.Agents.Setup(r => r.GetByIdAsync(agent.AgentId)).ReturnsAsync(new Agent { AgentId = agent.AgentId, OwnerUserId = null });

        var result = await Tool("obter_agente").InvokeAsync(McpTestContext.Context("obter_agente", services: _ctx.Provider));

        Assert.True(result.IsError);
        Assert.Equal(AgentFunctionRunner.NotFoundMessage, McpTestContext.Text(result));
    }

    [Fact]
    public async Task Invoke_ShouldRefuseAnUnauthenticatedRequest()
    {
        var anonymous = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());

        await Assert.ThrowsAsync<McpException>(() =>
            Tool("quem_sou_eu").InvokeAsync(McpTestContext.Context("quem_sou_eu", user: anonymous, services: _ctx.Provider)).AsTask());
    }

    [Fact]
    public async Task Invoke_ShouldRefuseACredentialField_WithoutSaving()
    {
        _ctx.Arrange();

        var result = await Tool("atualizar_agente").InvokeAsync(McpTestContext.Context("atualizar_agente",
            McpTestContext.Arguments(("description", "x"), ("whatsappToken", "WPP")), services: _ctx.Provider));

        Assert.True(result.IsError);
        Assert.Contains("'whatsappToken'", McpTestContext.Text(result));
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public void From_ShouldPutThePartialResultInASecondBlock_WhenTheAgentTestFails()
    {
        var result = McpToolResults.From(AgentFunctionResult.Fail("modelo caiu", details: new AgentTestResultInfo { AssistantResponse = "parcial" }));

        Assert.True(result.IsError);
        Assert.Equal(2, result.Content.Count);
        Assert.Contains("parcial", McpTestContext.Text(result));
    }

    // ---------- Conta congelada (feature 033, T038) ----------

    [Fact]
    public async Task Invoke_ShouldRefuseEveryTool_WithThePlanExpiredMessage_WhenFrozen()
    {
        _ctx.Arrange(PlanKeys.Business);
        var freeze = new Mock<AvaBot.Application.Services.Plans.IAgentFreezeService>();
        freeze.Setup(f => f.GetAsync(It.IsAny<Agent>()))
            .ReturnsAsync(new AvaBot.Application.Services.Plans.AgentFreezeState(true, new DateOnly(2026, 12, 4)));
        _ctx.Services.AddSingleton(freeze.Object);

        foreach (var name in new[] { "quem_sou_eu", "obter_agente", "atualizar_agente" })
        {
            var result = await Tool(name).InvokeAsync(McpTestContext.Context(name,
                McpTestContext.Arguments(("description", "nova")), services: _ctx.Provider));

            Assert.True(result.IsError);
            Assert.Equal("O plano do agente venceu em 04/12/2026. O dono precisa pagar para reativar.", McpTestContext.Text(result));
        }

        Assert.Empty(_ctx.WrittenLogs);
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_ShouldRun_WhenTheFreezeServiceSaysNotFrozen()
    {
        _ctx.Arrange(PlanKeys.Business);
        var freeze = new Mock<AvaBot.Application.Services.Plans.IAgentFreezeService>();
        freeze.Setup(f => f.GetAsync(It.IsAny<Agent>())).ReturnsAsync(AvaBot.Application.Services.Plans.AgentFreezeState.NotFrozen);
        _ctx.Services.AddSingleton(freeze.Object);

        var result = await Tool("quem_sou_eu").InvokeAsync(McpTestContext.Context("quem_sou_eu", services: _ctx.Provider));

        Assert.NotEqual(true, result.IsError);
        freeze.Verify(f => f.GetAsync(It.Is<Agent>(a => a.AgentId == McpTestContext.AgentId)), Times.Once);
    }
}
