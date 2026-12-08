using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>Modelos de IA do agente (antes AiModelToolsTest, feature 027): a chave nunca entra nem sai.</summary>
public class AiModelFunctionsTest
{
    private readonly AgentFunctionTestContext _ctx = new();
    private readonly Mock<ISecretProtector> _protectorMock = new();

    public AiModelFunctionsTest()
    {
        var catalog = new AiModelsSettings();
        catalog.OpenAI.Models = new List<string> { "gpt-4o", "gpt-4o-mini" };
        catalog.Qwen.Models = new List<string> { "qwen3.7-plus" };
        catalog.Claude.Models = new List<string> { "claude-sonnet-5-5" };

        var quotaMock = new Mock<ITokenQuotaService>();
        quotaMock.Setup(q => q.GetStatusAsync(It.IsAny<long>(), It.IsAny<bool>()))
            .ReturnsAsync((long _, bool applies) => new TokenQuotaInfo { AppliesToAgent = applies });
        _protectorMock.Setup(p => p.Protect(It.IsAny<string>())).Returns("ENC-NOVA");

        _ctx.Services.AddSingleton(new AgentAiConfigService(
            _ctx.Agents.Object,
            _protectorMock.Object,
            new Mock<IAiConnectionResolver>().Object,
            new Mock<IAiService>().Object,
            quotaMock.Object,
            Options.Create(catalog),
            Options.Create(new AvaBotModelsSettings { Provider = AiProvider.Qwen, Model = "qwen3.7-plus", ApiKey = "k" })));
    }

    private Agent Arrange(Agent agent)
    {
        agent.AgentId = AgentFunctionTestContext.AgentId;
        agent.OwnerUserId = AgentFunctionTestContext.OwnerId;
        agent.Slug = "suporte";
        return _ctx.Arrange(agent);
    }

    private static Agent OwnOpenAIAgentWithKey() => new()
    {
        AiMode = AiMode.Own,
        AiProvider = AiProvider.OpenAI,
        ChatModel = "gpt-4o",
        SystemPrompt = "prompt",
        AiApiKeyEncrypted = "ENC-sk-live-segredo"
    };

    [Fact]
    public async Task ObterModelosIa_ShouldReportTheSavedKey_WithoutItsValue()
    {
        Arrange(OwnOpenAIAgentWithKey());

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_modelos_ia"));

        Assert.Contains("\"hasApiKey\":true", json);
        Assert.DoesNotContain("ENC-sk-live-segredo", json);
        Assert.DoesNotContain("\"apiKey\"", json);
    }

    [Fact]
    public async Task AtualizarModelosIa_ShouldRefuseOwnMode_WhenThereIsNoSavedKey()
    {
        var agent = Arrange(new Agent { AiMode = AiMode.AvaBot, SystemPrompt = "prompt", ChatModel = "" });

        var result = await _ctx.RunAsync("atualizar_modelos_ia", new { mode = "own", provider = "openai", model = "gpt-4o" });

        Assert.Contains("Modelos de IA", AgentFunctionTestContext.Error(result));
        Assert.Equal(AiMode.AvaBot, agent.AiMode);
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarModelosIa_ShouldRefuseTheWholeCall_WhenAKeyIsSent()
    {
        var agent = Arrange(new Agent { AiMode = AiMode.AvaBot, SystemPrompt = "prompt", ChatModel = "" });

        var result = await _ctx.RunAsync("atualizar_modelos_ia",
            new Dictionary<string, object?> { ["mode"] = "own", ["provider"] = "openai", ["model"] = "gpt-4o", ["apiKey"] = "sk-pelo-mcp" });

        Assert.Contains("'apiKey'", AgentFunctionTestContext.Error(result));
        Assert.Null(agent.AiApiKeyEncrypted);
        Assert.Equal(AiMode.AvaBot, agent.AiMode);
        _protectorMock.Verify(p => p.Protect(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarModelosIa_ShouldChangeTheModel_KeepingTheSavedKey()
    {
        var agent = Arrange(OwnOpenAIAgentWithKey());

        var result = await _ctx.RunAsync("atualizar_modelos_ia",
            new { mode = "own", provider = "openai", model = "gpt-4o-mini", systemPrompt = "Novo" });

        var json = AgentFunctionTestContext.Json(result);
        Assert.Equal("gpt-4o-mini", agent.ChatModel);
        Assert.Equal("Novo", agent.SystemPrompt);
        Assert.Equal("ENC-sk-live-segredo", agent.AiApiKeyEncrypted);
        Assert.DoesNotContain("ENC-sk-live-segredo", json);
    }

    [Fact]
    public async Task AtualizarModelosIa_ShouldReturnTheValidatorMessage_ForAnUnknownMode()
    {
        var agent = Arrange(OwnOpenAIAgentWithKey());

        var result = await _ctx.RunAsync("atualizar_modelos_ia", new { mode = "turbo" });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
        Assert.Equal("gpt-4o", agent.ChatModel);
        _ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }
}
