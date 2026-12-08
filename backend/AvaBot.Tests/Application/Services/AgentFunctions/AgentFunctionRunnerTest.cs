using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.Application.Services.AgentFunctions;

/// <summary>
/// Regras comuns do AgentFunctionRunner (feature 029, research R3, R4, R7): origem, guarda de credenciais,
/// agente acessivel, MCP e recurso no plano, dono, mapa de erros e registro de uso.
/// </summary>
public class AgentFunctionRunnerTest
{
    private readonly AgentFunctionTestContext _ctx = new();
    private int _executions;
    private AgentFunctionContext? _seenContext;

    private AgentFunction Fake(
        string name = "funcao_teste",
        Func<AgentFunctionContext, Task<object>>? body = null,
        bool toToken = true,
        bool toPanel = true,
        bool ownerOnly = false,
        PlanFeature? feature = null) => new()
    {
        Name = name,
        Title = "Funcao de teste",
        Description = "Teste",
        AvailableToToken = toToken,
        AvailableToPanel = toPanel,
        OwnerOnly = ownerOnly,
        RequiredFeature = feature,
        Handler = (ctx, _, _) =>
        {
            _executions++;
            _seenContext = ctx;
            return body?.Invoke(ctx) ?? Task.FromResult<object>(new McpMessageInfo { Message = "ok" });
        }
    };

    private Task<AgentFunctionResult> Run(IAgentFunction function, object? args = null,
        AgentFunctionSource source = AgentFunctionSource.Token, long? actingUserId = null, long agentId = AgentFunctionTestContext.AgentId) =>
        _ctx.Runner().RunAsync(function, _ctx.Context(source, actingUserId, agentId), AgentFunctionTestContext.Args(args));

    // ---------- Origem ----------

    [Fact]
    public async Task ShouldRefuse_AFunctionUnavailableToTheToken()
    {
        _ctx.Arrange();

        var result = await Run(Fake(toToken: false));

        Assert.Equal(AgentFunctionRunner.UnavailableMessage("funcao_teste"), result.ErrorMessage);
        Assert.Equal(0, _executions);
    }

    [Fact]
    public async Task ShouldRefuse_AFunctionUnavailableToThePanel()
    {
        _ctx.Arrange();

        var result = await Run(Fake(toPanel: false), source: AgentFunctionSource.Panel);

        Assert.False(result.Success);
        Assert.Equal(0, _executions);
    }

    [Theory]
    [InlineData(AgentFunctionSource.Token, true, false, true)]
    [InlineData(AgentFunctionSource.Token, false, true, false)]
    [InlineData(AgentFunctionSource.Panel, true, false, false)]
    [InlineData(AgentFunctionSource.Panel, false, true, true)]
    public void IsAvailable_ShouldFollowTheSource(AgentFunctionSource source, bool toToken, bool toPanel, bool expected)
    {
        Assert.Equal(expected, AgentFunctionRunner.IsAvailable(Fake(toToken: toToken, toPanel: toPanel), source));
    }

    // ---------- Guarda de credenciais ----------

    [Theory]
    [InlineData("apiKey")]
    [InlineData("TOKEN")]
    [InlineData("clientSecret")]
    [InlineData("senha")]
    public async Task ShouldRefuseTheWholeCall_BeforeRunning_WhenACredentialFieldIsSent(string field)
    {
        _ctx.Arrange();

        var result = await Run(Fake(), new Dictionary<string, object?> { ["description"] = "x", [field] = "valor" });

        Assert.Equal(AgentFunctionSecretGuard.RefusalMessage(field), result.ErrorMessage);
        Assert.Equal(0, _executions);
        // A recusa nao consulta nem o agente.
        _ctx.Agents.Verify(r => r.GetByIdAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    // ---------- Agente, plano e dono ----------

    [Fact]
    public async Task ShouldAnswerNotFound_WhenTheAgentIsNotAccessibleToWhoActs()
    {
        var result = await Run(Fake(), agentId: 404);

        Assert.Equal(AgentFunctionRunner.NotFoundMessage, result.ErrorMessage);
        Assert.Null(result.ErrorCode);
        Assert.Equal(0, _executions);
    }

    [Fact]
    public async Task ShouldAnswerNotFound_InThePanel_WhenThePersonIsNoLongerAMember()
    {
        _ctx.Arrange();

        var result = await Run(Fake(), source: AgentFunctionSource.Panel, actingUserId: 555);

        Assert.Equal(AgentFunctionRunner.NotFoundMessage, result.ErrorMessage);
        Assert.Equal(0, _executions);
    }

    [Fact]
    public async Task ShouldExecuteWithTheResolvedAgent()
    {
        var agent = _ctx.Arrange();

        var result = await Run(Fake());

        Assert.True(result.Success);
        Assert.Same(agent, _seenContext!.Agent);
        Assert.Equal(AgentFunctionTestContext.OwnerId, _seenContext.ActingUserId);
    }

    [Theory]
    [InlineData(PlanKeys.Free)]
    [InlineData(PlanKeys.Basic)]
    [InlineData(PlanKeys.Pro)]
    public async Task ShouldRefuseWithThePlanCode_WhenThePlanHasNoMcp(string planKey)
    {
        _ctx.Arrange(planKey);

        var result = await Run(Fake());

        Assert.Equal("plan_feature_unavailable", result.ErrorCode);
        Assert.Contains("não inclui o MCP", result.ErrorMessage);
        Assert.Equal(0, _executions);
    }

    [Fact]
    public async Task ShouldRefuse_WhenThePlanHasMcpButNotTheRequiredFeature()
    {
        _ctx.Arrange(PlanKeys.Business);

        var result = await Run(Fake(feature: PlanFeature.PowerBI));

        Assert.Equal("plan_feature_unavailable", result.ErrorCode);
        Assert.Contains("Power BI", result.ErrorMessage);
        Assert.Equal(0, _executions);
    }

    [Theory]
    [InlineData(PlanFeature.Telegram)]
    [InlineData(PlanFeature.Whatsapp)]
    [InlineData(PlanFeature.Mcp)]
    public async Task ShouldRun_WhenThePlanIncludesTheRequiredFeature(PlanFeature feature)
    {
        _ctx.Arrange(PlanKeys.Business);

        var result = await Run(Fake(feature: feature));

        Assert.True(result.Success, result.ErrorMessage);
    }

    [Fact]
    public async Task OwnerOnly_ShouldRefuseAMember()
    {
        _ctx.Arrange(AgentFunctionTestContext.NewAgent(), memberToo: true);

        var result = await Run(Fake(ownerOnly: true), source: AgentFunctionSource.Panel, actingUserId: AgentFunctionTestContext.MemberId);

        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, result.ErrorMessage);
        Assert.Equal(0, _executions);
    }

    [Fact]
    public async Task OwnerOnly_ShouldRunForTheOwner()
    {
        _ctx.Arrange();

        var result = await Run(Fake(ownerOnly: true), source: AgentFunctionSource.Panel);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(1, _executions);
    }

    // ---------- Erros ----------

    [Fact]
    public async Task ShouldMapKnownExceptions_ToTheirMessages()
    {
        _ctx.Arrange();

        Assert.Equal("nao achei", (await Run(Fake(body: _ => throw new KeyNotFoundException("nao achei")))).ErrorMessage);
        Assert.Equal("argumento", (await Run(Fake(body: _ => throw new ArgumentException("argumento")))).ErrorMessage);
        Assert.Equal("operacao", (await Run(Fake(body: _ => throw new InvalidOperationException("operacao")))).ErrorMessage);
        Assert.Equal("sem permissao", (await Run(Fake(body: _ => throw new PowerBIApiException(403, "Forbidden", "sem permissao")))).ErrorMessage);
    }

    [Fact]
    public async Task ShouldHideTheDetail_OfUnknownExceptions()
    {
        _ctx.Arrange();

        var result = await Run(Fake(body: _ => throw new NullReferenceException("detalhe interno")));

        Assert.Equal(AgentFunctionErrors.InternalErrorMessage("funcao_teste"), result.ErrorMessage);
        Assert.DoesNotContain("detalhe interno", result.ErrorMessage);
    }

    [Fact]
    public async Task ShouldUseTheUnavailableSentence_WhenTheQuotaIsExhausted()
    {
        _ctx.Arrange();

        var result = await Run(Fake(body: _ => throw new TokenQuotaExceededException(AgentFunctionTestContext.AgentId)));

        Assert.Equal(AiServiceUnavailable.Message, result.ErrorMessage);
    }

    [Fact]
    public async Task ShouldCarryThePartialResult_WhenTheAgentTestFails()
    {
        _ctx.Arrange();
        var partial = new AgentTestResultInfo { AssistantResponse = "parcial" };

        var result = await Run(Fake(body: _ => throw new AgentTestFailedException("modelo caiu", partial, new Exception("x"))));

        Assert.Equal("modelo caiu", result.ErrorMessage);
        Assert.Same(partial, result.ErrorDetails);
    }

    [Fact]
    public async Task ShouldPropagateCancellation()
    {
        _ctx.Arrange();

        await Assert.ThrowsAsync<OperationCanceledException>(() => Run(Fake(body: _ => throw new OperationCanceledException())));
    }

    // ---------- Registro de uso (FR-015) ----------

    [Fact]
    public async Task Log_ByToken_ShouldRecordTheTokenAndNoUser_WithoutArguments()
    {
        _ctx.Arrange();

        await Run(Fake(), new { description = "CONTEUDO-SIGILOSO" });

        var log = Assert.Single(_ctx.WrittenLogs);
        Assert.Equal(AgentFunctionTestContext.AgentId, log.AgentId);
        Assert.Equal("funcao_teste", log.FunctionName);
        Assert.Equal(AgentFunctionSource.Token, log.Source);
        Assert.Equal(AgentFunctionTestContext.TokenId, log.AgentMcpTokenId);
        Assert.Null(log.UserId);
        Assert.True(log.Success);
        Assert.Null(log.ErrorMessage);
        Assert.True(log.CreatedAt > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task Log_InThePanel_ShouldRecordThePersonAndNoToken()
    {
        _ctx.Arrange();

        await Run(Fake(), source: AgentFunctionSource.Panel);

        var log = Assert.Single(_ctx.WrittenLogs);
        Assert.Equal(AgentFunctionSource.Panel, log.Source);
        Assert.Equal(AgentFunctionTestContext.OwnerId, log.UserId);
        Assert.Null(log.AgentMcpTokenId);
    }

    [Fact]
    public async Task Log_ShouldRecordFailures_IncludingRefusalsBeforeExecution()
    {
        _ctx.Arrange(PlanKeys.Basic);

        await Run(Fake());
        await Run(Fake(toToken: false));
        await Run(Fake(), new Dictionary<string, object?> { ["apiKey"] = "x" });

        Assert.Equal(3, _ctx.WrittenLogs.Count);
        Assert.All(_ctx.WrittenLogs, l => Assert.False(l.Success));
        Assert.All(_ctx.WrittenLogs, l => Assert.False(string.IsNullOrEmpty(l.ErrorMessage)));
    }

    [Fact]
    public async Task Log_ShouldTruncateTheErrorMessage()
    {
        _ctx.Arrange();

        var result = await Run(Fake(body: _ => throw new InvalidOperationException(new string('x', 900))));

        Assert.Equal(900, result.ErrorMessage!.Length);
        Assert.Equal(AgentFunctionLog.ErrorMessageMaxLength, _ctx.WrittenLogs.Single().ErrorMessage!.Length);
    }

    [Fact]
    public async Task Log_Failure_ShouldNotBreakTheFunction()
    {
        _ctx.Arrange();
        _ctx.Logs.Setup(l => l.InsertAsync(It.IsAny<AgentFunctionLog>())).ThrowsAsync(new Exception("banco fora"));

        var result = await Run(Fake());

        Assert.True(result.Success);
        Assert.Equal(1, _executions);
    }
}
