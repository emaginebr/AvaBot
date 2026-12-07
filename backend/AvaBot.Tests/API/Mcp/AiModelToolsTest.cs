using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using AvaBot.API.Mcp;
using AvaBot.API.Mcp.Tools;
using AvaBot.API.Validators;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Mcp;

/// <summary>Ferramentas MCP de modelos de IA (feature 027, T060): a chave nunca entra nem sai.</summary>
public class AiModelToolsTest
{
    private const long OwnerId = McpTestContext.UserId;
    private const long AgentId = 31;
    private readonly Mock<IAgentRepository<Agent>> _repoMock = new();
    private readonly Mock<ISecretProtector> _protectorMock = new();
    private readonly McpCaller _caller = new(OwnerId, McpTestContext.KeyId, "Claude");
    private readonly AiModelTools _sut;
    private Agent _agent = new();

    public AiModelToolsTest()
    {
        var catalog = new AiModelsSettings();
        catalog.OpenAI.Models = new List<string> { "gpt-4o", "gpt-4o-mini" };
        catalog.Qwen.Models = new List<string> { "qwen3.7-plus" };
        catalog.Claude.Models = new List<string> { "claude-sonnet-5-5" };

        var quotaMock = new Mock<ITokenQuotaService>();
        quotaMock.Setup(q => q.GetStatusAsync(It.IsAny<long>(), It.IsAny<bool>()))
            .ReturnsAsync((long _, bool applies) => new TokenQuotaInfo { AppliesToAgent = applies });
        _protectorMock.Setup(p => p.Protect(It.IsAny<string>())).Returns("ENC-NOVA");
        _repoMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var service = new AgentAiConfigService(
            _repoMock.Object,
            _protectorMock.Object,
            new Mock<IAiConnectionResolver>().Object,
            new Mock<IAiService>().Object,
            quotaMock.Object,
            Options.Create(catalog),
            Options.Create(new AvaBotModelsSettings { Provider = AiProvider.Qwen, Model = "qwen3.7-plus", ApiKey = "k" }));

        IValidator<AgentAiConfigUpdateInfo> validator = new AgentAiConfigUpdateInfoValidator();
        _sut = new AiModelTools(service, validator, AvaBot.Tests.API.Controllers.ControllerTestHelpers.McpAccess(_repoMock.Object), NullLogger<AiModelTools>.Instance);
    }

    private void ArrangeAgent(Agent agent)
    {
        agent.AgentId = AgentId;
        agent.OwnerUserId = OwnerId;
        _agent = agent;
        _repoMock.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(agent);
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
        ArrangeAgent(OwnOpenAIAgentWithKey());

        var result = await _sut.ObterModelosIaAsync(_caller, AgentId);

        Assert.NotEqual(true, result.IsError);
        var text = McpTestContext.Text(result);
        Assert.Contains("\"hasApiKey\":true", text);
        Assert.DoesNotContain("ENC-sk-live-segredo", text);
        Assert.DoesNotContain("\"apiKey\"", text);
    }

    [Fact]
    public async Task AtualizarModelosIa_ShouldRefuseOwnMode_WhenThereIsNoSavedKey()
    {
        ArrangeAgent(new Agent { AiMode = AiMode.AvaBot, SystemPrompt = "prompt", ChatModel = "" });

        var result = await _sut.AtualizarModelosIaAsync(_caller, AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o" });

        Assert.True(result.IsError);
        Assert.Contains("Modelos de IA", McpTestContext.Text(result));
        Assert.Equal(AiMode.AvaBot, _agent.AiMode);
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarModelosIa_ShouldIgnoreAnyKeySentInTheRequest()
    {
        ArrangeAgent(new Agent { AiMode = AiMode.AvaBot, SystemPrompt = "prompt", ChatModel = "" });

        var result = await _sut.AtualizarModelosIaAsync(_caller, AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o", ApiKey = "sk-pelo-mcp" });

        Assert.True(result.IsError);
        Assert.Null(_agent.AiApiKeyEncrypted);
        _protectorMock.Verify(p => p.Protect(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AtualizarModelosIa_ShouldChangeTheModel_KeepingTheSavedKey()
    {
        ArrangeAgent(OwnOpenAIAgentWithKey());

        var result = await _sut.AtualizarModelosIaAsync(_caller, AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o-mini", SystemPrompt = "Novo" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("gpt-4o-mini", _agent.ChatModel);
        Assert.Equal("Novo", _agent.SystemPrompt);
        Assert.Equal("ENC-sk-live-segredo", _agent.AiApiKeyEncrypted);
        Assert.DoesNotContain("ENC-sk-live-segredo", McpTestContext.Text(result));
    }
}
