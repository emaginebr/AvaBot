using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.AgentFunctions;

/// <summary>
/// Funcoes do agente no chat do painel (feature 029, FR-009 a FR-013, research R5 e R6): quando o toolset e
/// montado, quais funcoes entram e como a execucao passa pelo runner e pela confirmacao.
/// </summary>
public class AgentFunctionToolsetTest
{
    private const long AgentId = AgentFunctionTestContext.AgentId;
    private readonly AgentFunctionTestContext _ctx = new();
    private readonly Mock<IKnowledgeFileRepository<KnowledgeFile>> _fileRepoMock = new();
    private readonly List<AgentFunctionEvent> _events = new();

    public AgentFunctionToolsetTest()
    {
        _ctx.Services.AddSingleton(new KnowledgeFileService(_ctx.Agents.Object, _fileRepoMock.Object,
            new Mock<IKnowledgeChunkRepository>().Object, new Mock<IServiceScopeFactory>().Object));
        _fileRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync(new List<KnowledgeFile>
        {
            new() { KnowledgeFileId = 5, AgentId = AgentId, FileName = "politica.md" },
            new() { KnowledgeFileId = 6, AgentId = AgentId, FileName = "precos.md" }
        });
        _fileRepoMock.Setup(r => r.GetByIdAsync(5)).ReturnsAsync(new KnowledgeFile { KnowledgeFileId = 5, AgentId = AgentId, FileName = "politica.md" });
        _fileRepoMock.Setup(r => r.GetByIdAsync(6)).ReturnsAsync(new KnowledgeFile { KnowledgeFileId = 6, AgentId = AgentId, FileName = "precos.md" });
    }

    private Task<AgentFunctionToolsetResult> GetAsync(Agent agent, ChatSession? session, int? maxCalls = null) =>
        _ctx.ToolProvider(maxCalls).GetToolsetAsync(agent, session, e => { _events.Add(e); return Task.CompletedTask; });

    private async Task<AgentFunctionToolset> ToolsetAsync(Agent agent, long panelUserId = AgentFunctionTestContext.OwnerId, int? maxCalls = null)
    {
        var result = await GetAsync(agent, AgentFunctionTestContext.PanelSession(panelUserId), maxCalls);
        Assert.NotNull(result.Toolset);
        return result.Toolset!;
    }

    private static ChatToolCall Call(string name, string? args = null) => new() { Id = "c1", Name = name, ArgumentsJson = args ?? "{}" };

    // ---------- Quando o toolset existe (R5) ----------

    public static IEnumerable<object?[]> NotPanelSessions() =>
    [
        [null],
        [new ChatSession { ChatSessionId = 1, AgentId = AgentId, Channel = AiUsageChannel.Web, PanelUserId = AgentFunctionTestContext.OwnerId }],
        [new ChatSession { ChatSessionId = 1, AgentId = AgentId, Channel = AiUsageChannel.Widget }],
        [new ChatSession { ChatSessionId = 1, AgentId = AgentId, Channel = AiUsageChannel.Panel, PanelUserId = null }],
        [new ChatSession { ChatSessionId = 1, AgentId = 99, Channel = AiUsageChannel.Panel, PanelUserId = AgentFunctionTestContext.OwnerId }]
    ];

    [Theory]
    [MemberData(nameof(NotPanelSessions))]
    public async Task GetToolset_ShouldOfferNothing_OutsideARecordedPanelSessionOfThisAgent(ChatSession? session)
    {
        var agent = _ctx.Arrange();

        var result = await GetAsync(agent, session);

        Assert.False(AgentFunctionToolProvider.IsPanelSession(session, AgentId));
        Assert.Null(result.Toolset);
        Assert.Null(result.PromptNotice);
    }

    [Fact]
    public async Task GetToolset_ShouldOfferNothing_WhenThePersonIsNoLongerAMember()
    {
        var agent = _ctx.Arrange();

        var result = await GetAsync(agent, AgentFunctionTestContext.PanelSession(panelUserId: 555));

        Assert.Null(result.Toolset);
        Assert.Null(result.PromptNotice);
    }

    [Theory]
    [InlineData(PlanKeys.Free)]
    [InlineData(PlanKeys.Basic)]
    [InlineData(PlanKeys.Pro)]
    public async Task GetToolset_ShouldOfferOnlyThePlanNotice_WhenThePlanHasNoMcp(string planKey)
    {
        var agent = _ctx.Arrange(planKey);

        var result = await GetAsync(agent, AgentFunctionTestContext.PanelSession());

        Assert.Null(result.Toolset);
        Assert.NotNull(result.PromptNotice);
        Assert.Contains("não inclui o MCP", result.PromptNotice);
        Assert.Contains("Business", result.PromptNotice);
    }

    [Fact]
    public async Task GetToolset_WithMax_ShouldOfferEveryPanelFunction_WithoutTestarAgente()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange(PlanKeys.Max));

        var names = toolset.Definitions.Select(d => d.Name).ToList();
        Assert.Equal(_ctx.Catalog.ForPanel().Select(f => f.Name).OrderBy(n => n), names.OrderBy(n => n));
        Assert.DoesNotContain("testar_agente", names);
        Assert.Contains("definir_agente_ativo", names);
        Assert.All(toolset.Definitions, d => Assert.DoesNotContain("agentId", d.ParametersJsonSchema));
    }

    [Fact]
    public async Task GetToolset_WithBusiness_ShouldLeaveOutThePowerBIFunctions()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange(PlanKeys.Business));

        var names = toolset.Definitions.Select(d => d.Name).ToList();
        Assert.DoesNotContain(names, n => n.Contains("powerbi"));
        Assert.Contains("obter_whatsapp", names);
        Assert.Contains("obter_telegram", names);
        Assert.Equal(_ctx.Catalog.ForPanel().Count(f => f.RequiredFeature != PlanFeature.PowerBI), names.Count);
    }

    [Fact]
    public async Task GetToolset_ShouldWorkForAMember_NotOnlyForTheOwner()
    {
        var agent = _ctx.Arrange(AgentFunctionTestContext.NewAgent(), memberToo: true);

        var result = await GetAsync(agent, AgentFunctionTestContext.PanelSession(AgentFunctionTestContext.MemberId));

        Assert.NotNull(result.Toolset);
    }

    [Fact]
    public async Task MaxCalls_ShouldDefaultToEight_AndFollowTheConfiguration()
    {
        var agent = _ctx.Arrange();

        Assert.Equal(AgentFunctionToolset.DefaultMaxCallsPerMessage, (await ToolsetAsync(agent)).MaxCalls);
        Assert.Equal(3, (await ToolsetAsync(agent, maxCalls: 3)).MaxCalls);
        Assert.Equal(8, AgentFunctionToolset.DefaultMaxCallsPerMessage);
    }

    [Fact]
    public async Task SystemPromptAddendum_ShouldExplainManagementAndConfirmation()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange());

        Assert.Equal(AgentFunctionToolset.PromptAddendum, toolset.SystemPromptAddendum);
        Assert.Contains("requiresConfirmation", toolset.SystemPromptAddendum);
        Assert.Contains("credenciais", toolset.SystemPromptAddendum);
    }

    // ---------- Execucao ----------

    [Fact]
    public async Task Execute_ShouldRunAsThePanelPerson_AndReportProgress()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange());

        var json = await toolset.ExecuteAsync(Call("quem_sou_eu"), CancellationToken.None);

        using var doc = JsonDocument.Parse(json);
        Assert.Equal(AgentFunctionTestContext.PanelUserName, doc.RootElement.GetProperty("usuario").GetProperty("nome").GetString());
        Assert.Equal(new[] { AgentFunctionEvent.Running, AgentFunctionEvent.Done }, _events.Select(e => e.Status));
        Assert.All(_events, e => Assert.Equal("quem_sou_eu", e.Name));

        var log = Assert.Single(_ctx.WrittenLogs);
        Assert.Equal(AgentFunctionSource.Panel, log.Source);
        Assert.Equal(AgentFunctionTestContext.OwnerId, log.UserId);
    }

    [Fact]
    public async Task Execute_ShouldReturnAnErrorJson_AndTheErrorEvent_WhenTheFunctionFails()
    {
        var agent = _ctx.Arrange(AgentFunctionTestContext.NewAgent(), memberToo: true);
        var toolset = await ToolsetAsync(agent, AgentFunctionTestContext.MemberId);

        var json = await toolset.ExecuteAsync(Call("definir_agente_ativo", "{\"active\":false}"), CancellationToken.None);

        using var doc = JsonDocument.Parse(json);
        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, doc.RootElement.GetProperty("error").GetString());
        Assert.Equal(AgentFunctionEvent.Error, _events.Last().Status);
        Assert.Equal(1, agent.Status);
    }

    [Fact]
    public async Task Execute_ShouldRefuseAnUnknownFunction()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange());

        Assert.False(toolset.Handles("testar_agente"));
        var json = await toolset.ExecuteAsync(Call("testar_agente", "{\"question\":\"oi\"}"), CancellationToken.None);

        Assert.Contains("Funcao desconhecida: testar_agente", json);
        Assert.Empty(_ctx.WrittenLogs);
    }

    [Fact]
    public async Task Execute_ShouldRefuseArgumentsThatAreNotJson()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange());

        var json = await toolset.ExecuteAsync(Call("listar_documentos", "{nao-e-json"), CancellationToken.None);

        Assert.Contains("Argumentos invalidos", json);
    }

    [Fact]
    public async Task Execute_ShouldTreatEmptyArgumentsAsAnEmptyObject()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange());

        var json = await toolset.ExecuteAsync(new ChatToolCall { Id = "c", Name = "listar_documentos", ArgumentsJson = "" }, CancellationToken.None);

        Assert.Contains("politica.md", json);
    }

    [Fact]
    public async Task Execute_ShouldStopAtTheLimitOfCallsPerMessage()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange(), maxCalls: 2);

        await toolset.ExecuteAsync(Call("listar_documentos"), CancellationToken.None);
        await toolset.ExecuteAsync(Call("listar_documentos"), CancellationToken.None);
        var third = await toolset.ExecuteAsync(Call("listar_documentos"), CancellationToken.None);

        Assert.Contains("Limite de 2 funcoes por mensagem", third);
        Assert.Equal(2, _ctx.WrittenLogs.Count);
    }

    [Fact]
    public async Task Execute_ShouldIgnoreAFailureToReportProgress()
    {
        var agent = _ctx.Arrange();
        var result = await _ctx.ToolProvider().GetToolsetAsync(agent, AgentFunctionTestContext.PanelSession(),
            _ => throw new InvalidOperationException("websocket fechado"));

        var json = await result.Toolset!.ExecuteAsync(Call("listar_documentos"), CancellationToken.None);

        Assert.Contains("politica.md", json);
    }

    // ---------- Confirmacao (FR-011, R6) ----------

    [Fact]
    public async Task Irreversible_FirstCall_ShouldAskForConfirmation_WithoutExecuting()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange());

        var json = await toolset.ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("requiresConfirmation").GetBoolean());
        Assert.Contains("politica.md", doc.RootElement.GetProperty("summary").GetString());
        _fileRepoMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
        Assert.Empty(_events);
        Assert.Empty(_ctx.WrittenLogs);
    }

    [Fact]
    public async Task Irreversible_SameMessage_ShouldNeverExecute()
    {
        var toolset = await ToolsetAsync(_ctx.Arrange());

        await toolset.ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);
        var again = await toolset.ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);

        Assert.Contains("requiresConfirmation", again);
        _fileRepoMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Irreversible_NextMessage_WithTheSameArguments_ShouldExecute()
    {
        var agent = _ctx.Arrange();
        await (await ToolsetAsync(agent)).ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);

        // A pessoa confirma: nova mensagem, novo toolset (nova rodada).
        var next = await ToolsetAsync(agent);
        var json = await next.ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);

        Assert.Contains("Documento removido", json);
        _fileRepoMock.Verify(r => r.DeleteAsync(5), Times.Once);
    }

    [Fact]
    public async Task Irreversible_NextMessage_WithOtherArguments_ShouldAskAgain()
    {
        var agent = _ctx.Arrange();
        await (await ToolsetAsync(agent)).ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);

        var next = await ToolsetAsync(agent);
        var json = await next.ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":6}"), CancellationToken.None);

        Assert.Contains("requiresConfirmation", json);
        Assert.Contains("precos.md", json);
        _fileRepoMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Irreversible_ShouldExpire_WhenThePersonChangesTheSubject()
    {
        var agent = _ctx.Arrange();
        await (await ToolsetAsync(agent)).ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);
        await ToolsetAsync(agent);                 // mensagem sobre outro assunto
        var later = await ToolsetAsync(agent);

        var json = await later.ExecuteAsync(Call("remover_documento", "{\"knowledgeFileId\":5}"), CancellationToken.None);

        Assert.Contains("requiresConfirmation", json);
        _fileRepoMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Reversible_ShouldExecuteDirectly()
    {
        var agent = _ctx.Arrange();
        _fileRepoMock.Setup(r => r.CreateAsync(It.IsAny<KnowledgeFile>()))
            .ReturnsAsync((KnowledgeFile f) => { f.KnowledgeFileId = 30; return f; });
        var toolset = await ToolsetAsync(agent);

        var json = await toolset.ExecuteAsync(Call("adicionar_documento", "{\"fileName\":\"novo\",\"content\":\"texto\"}"), CancellationToken.None);

        Assert.DoesNotContain("requiresConfirmation", json);
        Assert.Contains("\"knowledgeFileId\":30", json);
    }
}
