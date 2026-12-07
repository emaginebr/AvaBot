using System.Text.Json;
using Xunit;
using Moq;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.Application.Services.AiConfig;

public class AgentAiConfigServiceTest
{
    private const long AgentId = 12;
    private const long UserId = 7;
    private const string AvaBotKey = "chave-avabot-ambiente";

    private readonly Mock<IAgentRepository<Agent>> _agentRepoMock = new();
    private readonly Mock<ISecretProtector> _protectorMock = new();
    private readonly Mock<IAiConnectionResolver> _resolverMock = new();
    private readonly Mock<IAiService> _aiServiceMock = new();
    private readonly Mock<ITokenQuotaService> _quotaMock = new();
    private readonly AiModelsSettings _catalog = new();
    private Agent _agent = new();

    public AgentAiConfigServiceTest()
    {
        _catalog.OpenAI.Models = new List<string> { "gpt-4o", "gpt-4o-mini" };
        _catalog.Qwen.Models = new List<string> { "qwen-plus", "qwen-max" };
        _catalog.Claude.Models = new List<string> { "claude-sonnet-4-5" };

        _protectorMock.Setup(p => p.Protect(It.IsAny<string>())).Returns((string plain) => "ENC(" + plain.Length + ")");
        _agentRepoMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);
        _quotaMock.Setup(q => q.GetStatusAsync(It.IsAny<long>(), It.IsAny<bool>()))
            .ReturnsAsync((long _, bool applies) => new TokenQuotaInfo { AppliesToAgent = applies });
    }

    private AgentAiConfigService CreateSut(AvaBotModelsSettings? avabot = null) => new(
        _agentRepoMock.Object,
        _protectorMock.Object,
        _resolverMock.Object,
        _aiServiceMock.Object,
        _quotaMock.Object,
        Options.Create(_catalog),
        Options.Create(avabot ?? new AvaBotModelsSettings { Provider = AiProvider.Qwen, Model = "qwen-plus", ApiKey = AvaBotKey }));

    private void ArrangeAgent(Agent agent)
    {
        agent.AgentId = AgentId;
        _agent = agent;
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId, UserId)).ReturnsAsync(agent);
    }

    private static Agent AvaBotAgent() => new() { AiMode = AiMode.AvaBot, SystemPrompt = "prompt", ChatModel = string.Empty };

    private static Agent OwnOpenAIAgent(string model = "gpt-4o") => new()
    {
        AiMode = AiMode.Own,
        AiProvider = AiProvider.OpenAI,
        ChatModel = model,
        AiApiKeyEncrypted = "ENC-SALVA",
        SystemPrompt = "prompt"
    };

    // ---------- Modelo da lista ----------

    [Fact]
    public async Task UpdateAsync_ShouldRefuseAModelOutsideTheList()
    {
        ArrangeAgent(AvaBotAgent());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-inventado", ApiKey = "sk-nova" }, UserId));

        Assert.Equal(AgentAiConfigService.ModelNotInListMessage, ex.Message);
        _agentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldAcceptTheCurrentModel_EvenOutsideTheList()
    {
        // Agentes migrados mantem o modelo antigo, mesmo que ele tenha saido do catalogo.
        ArrangeAgent(OwnOpenAIAgent("gpt-3.5-turbo"));

        var info = await CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-3.5-turbo" }, UserId);

        Assert.Equal("gpt-3.5-turbo", info.Model);
        _agentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRefuseTheCurrentModelName_UnderAnotherProvider()
    {
        ArrangeAgent(OwnOpenAIAgent("gpt-3.5-turbo"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "qwen", Model = "gpt-3.5-turbo", ApiKey = "k" }, UserId));

        Assert.Equal(AgentAiConfigService.ModelNotInListMessage, ex.Message);
    }

    // ---------- Chave ----------

    [Fact]
    public async Task UpdateAsync_ShouldRequireAKey_WhenSwitchingToOwnModelsWithoutASavedKey()
    {
        ArrangeAgent(AvaBotAgent());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o" }, UserId));

        Assert.Equal("Informe a chave de API.", ex.Message);
        Assert.Equal(AiMode.AvaBot, _agent.AiMode);
        _agentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRefuseAProviderChange_WithoutANewKey()
    {
        // A chave salva e da OpenAI; nao vale para o Claude.
        ArrangeAgent(OwnOpenAIAgent());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "claude", Model = "claude-sonnet-4-5" }, UserId));

        Assert.Equal(AgentAiConfigService.MissingKeyMessage, ex.Message);
        _agentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRefuse_WhenTheSavedKeyIsRemovedWithoutANewOne()
    {
        ArrangeAgent(OwnOpenAIAgent());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o", RemoveApiKey = true }, UserId));

        Assert.Equal(AgentAiConfigService.MissingKeyMessage, ex.Message);
    }

    [Fact]
    public async Task UpdateAsync_ShouldKeepTheSavedKey_WhenTheProviderIsTheSame()
    {
        ArrangeAgent(OwnOpenAIAgent());

        var info = await CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o-mini" }, UserId);

        Assert.Equal("ENC-SALVA", _agent.AiApiKeyEncrypted);
        Assert.Equal("gpt-4o-mini", _agent.ChatModel);
        Assert.True(info.HasApiKey);
        _protectorMock.Verify(p => p.Protect(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldEncryptTheNewKey_AndNeverReturnIt()
    {
        ArrangeAgent(AvaBotAgent());
        _protectorMock.Setup(p => p.Protect("sk-nova-123")).Returns("ENC-NOVA");

        var info = await CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "claude", Model = "claude-sonnet-4-5", ApiKey = "  sk-nova-123  " }, UserId);

        _protectorMock.Verify(p => p.Protect("sk-nova-123"), Times.Once);
        Assert.Equal("ENC-NOVA", _agent.AiApiKeyEncrypted);
        Assert.Equal(AiMode.Own, _agent.AiMode);
        Assert.Equal(AiProvider.Claude, _agent.AiProvider);
        Assert.Null(_agent.AiApiFormat);
        Assert.True(info.HasApiKey);
        Assert.Equal("own", info.Mode);
        Assert.Equal("claude", info.Provider);
        var json = JsonSerializer.Serialize(info);
        Assert.DoesNotContain("sk-nova-123", json);
        Assert.DoesNotContain("ENC-NOVA", json);
    }

    // ---------- MCP (allowKey: false) ----------

    [Fact]
    public async Task UpdateAsync_ShouldIgnoreTheKeyAndUseTheMcpMessage_WhenKeysAreNotAllowed()
    {
        ArrangeAgent(AvaBotAgent());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o", ApiKey = "sk-pelo-mcp" }, UserId, allowKey: false));

        Assert.Equal(AgentAiConfigService.McpMissingKeyMessage, ex.Message);
        _protectorMock.Verify(p => p.Protect(It.IsAny<string>()), Times.Never);
        _agentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldKeepTheSavedKey_WhenTheMcpSendsAKey()
    {
        ArrangeAgent(OwnOpenAIAgent());

        await CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o", ApiKey = "sk-pelo-mcp" }, UserId, allowKey: false);

        Assert.Equal("ENC-SALVA", _agent.AiApiKeyEncrypted);
        _protectorMock.Verify(p => p.Protect(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldNotSaveTheKey_WhenTheMcpSwitchesToAvaBot()
    {
        ArrangeAgent(AvaBotAgent());

        await CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "avabot", ApiKey = "sk-pelo-mcp" }, UserId, allowKey: false);

        Assert.Null(_agent.AiApiKeyEncrypted);
        _protectorMock.Verify(p => p.Protect(It.IsAny<string>()), Times.Never);
    }

    // ---------- Outros efeitos ----------

    [Fact]
    public async Task UpdateAsync_ShouldTrimThePrompt_AndKeepTheModeWhenNotInformed()
    {
        ArrangeAgent(AvaBotAgent());

        var info = await CreateSut().UpdateAsync(AgentId, new AgentAiConfigUpdateInfo { SystemPrompt = "  Novo prompt  " }, UserId);

        Assert.Equal("Novo prompt", _agent.SystemPrompt);
        Assert.Equal("Novo prompt", info.SystemPrompt);
        Assert.Equal(AiMode.AvaBot, _agent.AiMode);
        Assert.True(info.Quota.AppliesToAgent);
    }

    [Fact]
    public async Task UpdateAsync_ShouldKeepTheOwnConfiguration_WhenSwitchingBackToAvaBot()
    {
        ArrangeAgent(OwnOpenAIAgent());

        var info = await CreateSut().UpdateAsync(AgentId, new AgentAiConfigUpdateInfo { Mode = "avabot" }, UserId);

        Assert.Equal(AiMode.AvaBot, _agent.AiMode);
        Assert.Equal(AiProvider.OpenAI, _agent.AiProvider);
        Assert.Equal("ENC-SALVA", _agent.AiApiKeyEncrypted);
        Assert.True(info.Quota.AppliesToAgent);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRemoveTheKey_WhenAskedInAvaBotMode()
    {
        ArrangeAgent(OwnOpenAIAgent());

        var info = await CreateSut().UpdateAsync(AgentId, new AgentAiConfigUpdateInfo { Mode = "avabot", RemoveApiKey = true }, UserId);

        Assert.Null(_agent.AiApiKeyEncrypted);
        Assert.False(info.HasApiKey);
    }

    [Fact]
    public async Task UpdateAsync_ShouldMoveTheSavedConfigToTheNewProvider_WhenAKeyArrivesInAvaBotMode()
    {
        ArrangeAgent(OwnOpenAIAgent());

        await CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "avabot", Provider = "claude", ApiKey = "sk-ant-nova" }, UserId);

        Assert.Equal(AiMode.AvaBot, _agent.AiMode);
        Assert.Equal(AiProvider.Claude, _agent.AiProvider);
        Assert.Equal("claude-sonnet-4-5", _agent.ChatModel);
        Assert.Null(_agent.AiApiFormat);
        Assert.Equal("ENC(11)", _agent.AiApiKeyEncrypted);
    }

    [Fact]
    public async Task UpdateAsync_ShouldClearTheKeyAndMoveTheProvider_WhenTheProviderChangesWithoutKeyInAvaBotMode()
    {
        ArrangeAgent(OwnOpenAIAgent());

        await CreateSut().UpdateAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "avabot", Provider = "qwen", Model = "qwen-max" }, UserId);

        Assert.Null(_agent.AiApiKeyEncrypted);
        Assert.Equal(AiProvider.Qwen, _agent.AiProvider);
        Assert.Equal("qwen-max", _agent.ChatModel);
        Assert.Equal(AiApiFormat.OpenAICompatible, _agent.AiApiFormat);
    }

    [Fact]
    public async Task UpdateAsync_ShouldDefaultQwenToOpenAIFormat_AndKeepItsCustomUrl()
    {
        ArrangeAgent(AvaBotAgent());

        await CreateSut().UpdateAsync(AgentId, new AgentAiConfigUpdateInfo
        {
            Mode = "own", Provider = "qwen", Model = "qwen-max", ApiKey = "k", BaseUrl = "https://meu-qwen.example.com/v1/"
        }, UserId);

        Assert.Equal(AiApiFormat.OpenAICompatible, _agent.AiApiFormat);
        Assert.Equal("https://meu-qwen.example.com/v1", _agent.AiBaseUrl);
    }

    [Fact]
    public async Task UpdateAsync_ShouldDropTheCustomUrl_ForProvidersOtherThanQwen()
    {
        ArrangeAgent(AvaBotAgent());

        await CreateSut().UpdateAsync(AgentId, new AgentAiConfigUpdateInfo
        {
            Mode = "own", Provider = "openai", Model = "gpt-4o", ApiKey = "k", ApiFormat = "anthropic", BaseUrl = "https://proxy.example.com"
        }, UserId);

        Assert.Null(_agent.AiApiFormat);
        Assert.Null(_agent.AiBaseUrl);
    }

    [Fact]
    public async Task UpdateAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId, 99)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            CreateSut().UpdateAsync(AgentId, new AgentAiConfigUpdateInfo { Mode = "avabot" }, 99));
    }

    [Fact]
    public async Task GetAsync_ShouldReportOwnModeWithoutApplyingTheQuota()
    {
        ArrangeAgent(OwnOpenAIAgent());

        var info = await CreateSut().GetAsync(AgentId, UserId);

        Assert.Equal("own", info.Mode);
        Assert.Equal("openai", info.Provider);
        Assert.Equal("gpt-4o", info.Model);
        Assert.True(info.HasApiKey);
        Assert.False(info.Quota.AppliesToAgent);
        Assert.DoesNotContain("ENC-SALVA", JsonSerializer.Serialize(info));
    }

    // ---------- Catalogo ----------

    [Fact]
    public void GetCatalog_ShouldListTheProvidersAndMarkAvaBotConfigured_WithoutExposingTheKey()
    {
        var catalog = CreateSut().GetCatalog();

        Assert.Equal(new[] { "openai", "qwen", "claude" }, catalog.Providers.Select(p => p.Provider));
        Assert.Equal(new[] { "qwen-plus", "qwen-max" }, catalog.Providers.Single(p => p.Provider == "qwen").Models);
        Assert.True(catalog.Providers.Single(p => p.Provider == "qwen").RequiresApiFormat);
        Assert.NotNull(catalog.Providers.Single(p => p.Provider == "qwen").DefaultUrls);
        Assert.Null(catalog.Providers.Single(p => p.Provider == "openai").DefaultUrls);
        Assert.True(catalog.AvaBot.Configured);
        Assert.Equal("qwen", catalog.AvaBot.Provider);
        Assert.Equal("qwen-plus", catalog.AvaBot.Model);
        Assert.False(string.IsNullOrWhiteSpace(catalog.DefaultSystemPrompt));
        Assert.DoesNotContain(AvaBotKey, JsonSerializer.Serialize(catalog));
    }

    [Fact]
    public void GetCatalog_ShouldMarkAvaBotNotConfigured_WhenTheEnvironmentHasNoKey()
    {
        var catalog = CreateSut(new AvaBotModelsSettings { Provider = AiProvider.Qwen, Model = "qwen-plus", ApiKey = "" }).GetCatalog();

        Assert.False(catalog.AvaBot.Configured);
    }

    // ---------- Teste de conexao ----------

    [Fact]
    public async Task TestAsync_ShouldAnswerUnavailable_WhenAvaBotModelsAreNotConfigured()
    {
        ArrangeAgent(AvaBotAgent());

        var result = await CreateSut(new AvaBotModelsSettings { ApiKey = "" })
            .TestAsync(AgentId, new AgentAiConfigUpdateInfo { Mode = "avabot" }, UserId);

        Assert.False(result.Success);
        Assert.Equal(AiServiceUnavailable.Message, result.Message);
        _aiServiceMock.Verify(s => s.TestConnectionAsync(It.IsAny<long>(), It.IsAny<AiConnection>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TestAsync_ShouldUseTheSavedKey_WhenTheProviderIsTheSame()
    {
        var agent = OwnOpenAIAgent();
        agent.PowerBIEnabled = true;
        ArrangeAgent(agent);
        _protectorMock.Setup(p => p.Unprotect("ENC-SALVA")).Returns("sk-salva");
        var connection = new AiConnection { Mode = AiMode.Own, Provider = AiProvider.OpenAI, Model = "gpt-4o" };
        _resolverMock.Setup(r => r.Own(AiProvider.OpenAI, null, null, "gpt-4o", "sk-salva")).Returns(connection);
        _aiServiceMock.Setup(s => s.TestConnectionAsync(AgentId, connection, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AiConnectionCheckResult { Success = true, Message = "ok" });

        var result = await CreateSut().TestAsync(AgentId, new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o" }, UserId);

        Assert.True(result.Success);
        _agentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task TestAsync_ShouldRequireAKey_WhenTheProviderChanges()
    {
        ArrangeAgent(OwnOpenAIAgent());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().TestAsync(AgentId,
            new AgentAiConfigUpdateInfo { Mode = "own", Provider = "claude", Model = "claude-sonnet-4-5" }, UserId));

        Assert.Equal(AgentAiConfigService.MissingKeyMessage, ex.Message);
    }

    // ---------- Provedor e modelo efetivos ----------

    [Fact]
    public void ApplyEffective_ShouldFillTheAvaBotModel_OnlyInAvaBotMode()
    {
        var sut = CreateSut();
        var avabot = new AgentInfo { AiMode = "avabot" };
        var own = new AgentInfo { AiMode = "own", AiProvider = "openai", AiModel = "gpt-4o" };

        sut.ApplyEffective(avabot);
        sut.ApplyEffective(own);

        Assert.Equal("qwen", avabot.AiProvider);
        Assert.Equal("qwen-plus", avabot.AiModel);
        Assert.Equal("openai", own.AiProvider);
        Assert.Equal("gpt-4o", own.AiModel);
    }
}
