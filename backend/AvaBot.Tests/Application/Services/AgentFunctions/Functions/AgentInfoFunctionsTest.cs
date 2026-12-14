using System.Text.Json;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>
/// Funcoes do proprio agente (antes AgentToolsTest e AccountTools): o agente vem do contexto, nunca de um
/// agentId; credenciais saem so como indicadores; plano sem MCP recusa sem gravar; suspender e so do dono.
/// </summary>
public class AgentInfoFunctionsTest
{
    private readonly AgentFunctionTestContext _ctx = new();

    private Agent ArrangeWithSecrets(string planKey = PlanKeys.Max)
    {
        var agent = AgentFunctionTestContext.NewAgent(planKey);
        agent.AiApiKeyEncrypted = "ENC-sk-live";
        agent.TelegramBotToken = "123:TOKEN";
        agent.TelegramWebhookSecret = "WEBHOOK-SEGREDO";
        agent.WhatsappToken = "WPP";
        return _ctx.Arrange(agent);
    }

    // ---------- quem_sou_eu ----------

    [Fact]
    public async Task QuemSouEu_ByToken_ShouldDescribeTheAgentAndTheToken()
    {
        _ctx.Arrange(PlanKeys.Business);

        var result = await _ctx.RunAsync("quem_sou_eu");

        var json = AgentFunctionTestContext.Json(result);
        using var doc = JsonDocument.Parse(json);
        var agente = doc.RootElement.GetProperty("agente");
        Assert.Equal(AgentFunctionTestContext.AgentId, agente.GetProperty("id").GetInt64());
        Assert.Equal("suporte-loja", agente.GetProperty("slug").GetString());
        Assert.Equal("business", agente.GetProperty("plano").GetProperty("key").GetString());
        Assert.True(agente.GetProperty("recursos").GetProperty("mcp").GetBoolean());
        Assert.Equal(AgentFunctionTestContext.TokenName, doc.RootElement.GetProperty("token").GetProperty("nome").GetString());
        Assert.False(doc.RootElement.TryGetProperty("usuario", out _));
    }

    [Fact]
    public async Task QuemSouEu_InThePanel_ShouldDescribeThePersonInsteadOfAToken()
    {
        _ctx.Arrange();

        var result = await _ctx.RunAsync("quem_sou_eu", source: AgentFunctionSource.Panel);

        using var doc = JsonDocument.Parse(AgentFunctionTestContext.Json(result));
        var usuario = doc.RootElement.GetProperty("usuario");
        Assert.Equal(AgentFunctionTestContext.OwnerId, usuario.GetProperty("id").GetInt64());
        Assert.Equal(AgentFunctionTestContext.PanelUserName, usuario.GetProperty("nome").GetString());
        Assert.False(doc.RootElement.TryGetProperty("token", out _));
    }

    // ---------- obter_agente ----------

    [Fact]
    public async Task ObterAgente_ShouldReturnNotFound_WhenTheAgentIsNotAccessible()
    {
        // Agente sem acesso para quem age (ex.: dono removido): nenhum dado sai.
        var result = await _ctx.RunAsync("obter_agente", agentId: 999);

        Assert.Equal("Agente nao encontrado", AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ObterAgente_ShouldReturnIndicatorsOnly_NeverTokens()
    {
        ArrangeWithSecrets();

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_agente"));

        Assert.Contains("\"agentId\":12", json);
        Assert.Contains("\"hasAiApiKey\":true", json);
        Assert.Contains("\"telegramBotConfigured\":true", json);
        Assert.Contains("\"whatsappConfigured\":true", json);
        Assert.DoesNotContain("ENC-sk-live", json);
        Assert.DoesNotContain("123:TOKEN", json);
        Assert.DoesNotContain("WEBHOOK-SEGREDO", json);
        Assert.DoesNotContain("\"WPP\"", json);
        Assert.DoesNotContain("telegramBotToken", json);
    }

    [Fact]
    public async Task ObterAgente_ShouldShowTheChatLimits_ReadOnly()
    {
        var agent = _ctx.Arrange(PlanKeys.Max);
        agent.SessionsPerHourPerOrigin = 50;

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_agente"));

        // Feature 041: limites em uso, com o padrao e a faixa.
        Assert.Contains("\"chatLimits\"", json);
        Assert.Contains("\"key\":\"sessions_per_hour_per_origin\",\"value\":50,\"isDefault\":false", json);
        Assert.Contains("\"key\":\"questions_per_minute\",\"value\":10,\"isDefault\":true", json);
    }

    [Fact]
    public async Task ObterAgente_ShouldShowThePlan_AndTheEffectiveAvaBotModel()
    {
        _ctx.Arrange(PlanKeys.Business);

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_agente"));

        Assert.Contains("\"key\":\"business\"", json);
        Assert.Contains("\"mcp\":true", json);
        Assert.Contains("\"aiModel\":\"qwen-plus\"", json);
    }

    [Theory]
    [InlineData(PlanKeys.Free, "Gratuito")]
    [InlineData(PlanKeys.Basic, "Basic")]
    [InlineData(PlanKeys.Pro, "Pro")]
    public async Task ObterAgente_ShouldReturnThePlanMessage_WhenThePlanDoesNotIncludeMcp(string planKey, string planName)
    {
        ArrangeWithSecrets(planKey);

        var result = await _ctx.RunAsync("obter_agente");

        Assert.Equal($"O plano {planName} não inclui o MCP. Disponível a partir do plano Business.", AgentFunctionTestContext.Error(result));
        Assert.Equal("plan_feature_unavailable", result.ErrorCode);
    }

    // ---------- atualizar_agente ----------

    [Fact]
    public async Task AtualizarAgente_ShouldUpdatePartially_AndKeepSecrets()
    {
        var agent = ArrangeWithSecrets();

        var result = await _ctx.RunAsync("atualizar_agente", new { description = "mais formal", collectEmail = true });

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal("mais formal", agent.Description);
        Assert.True(agent.CollectEmail);
        Assert.Equal("Suporte Loja", agent.Name);
        Assert.Equal("prompt", agent.SystemPrompt);
        Assert.Equal("ENC-sk-live", agent.AiApiKeyEncrypted);
        Assert.Equal("123:TOKEN", agent.TelegramBotToken);
        Assert.DoesNotContain("123:TOKEN", AgentFunctionTestContext.Json(result));
    }

    [Fact]
    public async Task AtualizarAgente_ShouldRefuseWithoutSaving_WhenThePlanDoesNotIncludeMcp()
    {
        ArrangeWithSecrets(PlanKeys.Pro);

        var result = await _ctx.RunAsync("atualizar_agente", new { description = "x" });

        Assert.Contains("não inclui o MCP", AgentFunctionTestContext.Error(result));
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarAgente_ShouldReturnTheServiceMessage_WhenTheNameIsBlank()
    {
        ArrangeWithSecrets();

        var result = await _ctx.RunAsync("atualizar_agente", new { name = "  " });

        Assert.Equal("Nome e obrigatorio", AgentFunctionTestContext.Error(result));
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarAgente_ShouldRefuseTheWholeCall_WhenATokenFieldIsSent()
    {
        var agent = ArrangeWithSecrets();

        var result = await _ctx.RunAsync("atualizar_agente",
            new Dictionary<string, object?> { ["description"] = "nova", ["telegramBotToken"] = "999:NOVO" });

        Assert.Contains("'telegramBotToken'", AgentFunctionTestContext.Error(result));
        Assert.Null(agent.Description);
        Assert.Equal("123:TOKEN", agent.TelegramBotToken);
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    // ---------- definir_agente_ativo ----------

    [Fact]
    public async Task DefinirAgenteAtivo_InThePanel_ShouldSuspend_WhenThePersonIsTheOwner()
    {
        var agent = ArrangeWithSecrets();

        var result = await _ctx.RunAsync("definir_agente_ativo", new { active = false }, AgentFunctionSource.Panel);

        Assert.Contains("\"active\":false", AgentFunctionTestContext.Json(result));
        Assert.Equal(0, agent.Status);
    }

    [Fact]
    public async Task DefinirAgenteAtivo_InThePanel_ShouldRefuse_WhenThePersonIsOnlyAMember()
    {
        var agent = _ctx.Arrange(AgentFunctionTestContext.NewAgent(), memberToo: true);

        var result = await _ctx.RunAsync("definir_agente_ativo", new { active = false }, AgentFunctionSource.Panel,
            actingUserId: AgentFunctionTestContext.MemberId);

        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, AgentFunctionTestContext.Error(result));
        Assert.Equal(1, agent.Status);
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task DefinirAgenteAtivo_ByToken_ShouldBeUnavailable_EvenForTheOwner()
    {
        var agent = ArrangeWithSecrets();

        var result = await _ctx.RunAsync("definir_agente_ativo", new { active = false });

        Assert.Equal(AgentFunctionRunner.UnavailableMessage("definir_agente_ativo"), AgentFunctionTestContext.Error(result));
        Assert.Equal(1, agent.Status);
    }

    [Fact]
    public async Task DefinirAgenteAtivo_ShouldRequireTheActiveParameter()
    {
        ArrangeWithSecrets();

        var result = await _ctx.RunAsync("definir_agente_ativo", source: AgentFunctionSource.Panel);

        Assert.Equal(AgentFunctionArgs.RequiredMessage("active"), AgentFunctionTestContext.Error(result));
    }
}
