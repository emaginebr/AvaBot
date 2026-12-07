using Xunit;
using Moq;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.Infra.AppServices;

public class AiConnectionResolverTest
{
    private const long AgentId = 5;

    private readonly Mock<IAgentRepository<Agent>> _agentRepoMock = new();
    private readonly Mock<ISecretProtector> _protectorMock = new();
    private readonly AiModelsSettings _catalog = new();

    private AiConnectionResolver CreateSut(AvaBotModelsSettings? avabot = null) => new(
        _agentRepoMock.Object,
        _protectorMock.Object,
        Options.Create(_catalog),
        Options.Create(avabot ?? ConfiguredAvaBot()));

    private static AvaBotModelsSettings ConfiguredAvaBot() => new()
    {
        Provider = AiProvider.Qwen,
        Model = "qwen-plus",
        ApiFormat = AiApiFormat.OpenAICompatible,
        ApiKey = "chave-avabot"
    };

    private void ArrangeAgent(Agent agent)
    {
        agent.AgentId = AgentId;
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId)).ReturnsAsync(agent);
    }

    // ---------- Modo AvaBot ----------

    [Fact]
    public async Task ResolveAsync_ShouldUseTheAvaBotSettings_WhenTheAgentIsInAvaBotMode()
    {
        ArrangeAgent(new Agent { AiMode = AiMode.AvaBot, ChatModel = "gpt-4o", AiApiKeyEncrypted = "ENC" });

        var connection = await CreateSut().ResolveAsync(AgentId);

        Assert.Equal(AiMode.AvaBot, connection.Mode);
        Assert.Equal(AiProvider.Qwen, connection.Provider);
        Assert.Equal(AiApiFormat.OpenAICompatible, connection.Format);
        Assert.Equal("qwen-plus", connection.Model);
        Assert.Equal("chave-avabot", connection.ApiKey);
        Assert.Equal(_catalog.Qwen.OpenAICompatibleUrl, connection.BaseUrl);
        // A chave propria guardada nao e usada no modo AvaBot.
        _protectorMock.Verify(p => p.Unprotect(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResolveAsync_ShouldThrowAvaBotModelsNotConfigured_WhenTheEnvironmentHasNoKey()
    {
        ArrangeAgent(new Agent { AiMode = AiMode.AvaBot });
        var settings = ConfiguredAvaBot();
        settings.ApiKey = "";

        await Assert.ThrowsAsync<AvaBotModelsNotConfiguredException>(() => CreateSut(settings).ResolveAsync(AgentId));
    }

    [Fact]
    public void AvaBot_ShouldNotRequireTheKey_WhenAsked()
    {
        var settings = ConfiguredAvaBot();
        settings.ApiKey = "";

        var connection = CreateSut(settings).AvaBot(requireKey: false);

        Assert.Equal(AiMode.AvaBot, connection.Mode);
        Assert.Equal(string.Empty, connection.ApiKey);
    }

    [Fact]
    public void AvaBot_ShouldUseTheConfiguredBaseUrl_TrimmedWithoutTrailingSlash()
    {
        var settings = ConfiguredAvaBot();
        settings.BaseUrl = " https://proxy.example.com/v1/ ";

        var connection = CreateSut(settings).AvaBot();

        Assert.Equal("https://proxy.example.com/v1", connection.BaseUrl);
    }

    [Fact]
    public void AvaBot_ShouldUseTheAnthropicFormat_WhenTheProviderIsClaude()
    {
        var settings = ConfiguredAvaBot();
        settings.Provider = AiProvider.Claude;
        settings.Model = "claude-sonnet";

        var connection = CreateSut(settings).AvaBot();

        Assert.Equal(AiApiFormat.AnthropicCompatible, connection.Format);
        Assert.Equal(_catalog.Claude.BaseUrl, connection.BaseUrl);
    }

    [Fact]
    public void AvaBot_ShouldDisableThinking_ByDefault_ForQwen()
    {
        var connection = CreateSut().AvaBot();

        Assert.False(connection.EnableThinking);
    }

    [Fact]
    public void AvaBot_ShouldEnableThinking_WhenConfigured()
    {
        var settings = ConfiguredAvaBot();
        settings.EnableThinking = true;

        var connection = CreateSut(settings).AvaBot();

        Assert.True(connection.EnableThinking);
    }

    [Fact]
    public void AvaBot_ShouldNotSetThinking_ForProvidersOtherThanQwen()
    {
        var settings = ConfiguredAvaBot();
        settings.Provider = AiProvider.OpenAI;
        settings.Model = "gpt-4o";

        var connection = CreateSut(settings).AvaBot();

        Assert.Null(connection.EnableThinking);
    }

    // ---------- Modo proprio ----------

    [Fact]
    public async Task ResolveAsync_ShouldDecryptTheKey_WhenTheAgentUsesItsOwnModels()
    {
        ArrangeAgent(new Agent
        {
            AiMode = AiMode.Own,
            AiProvider = AiProvider.OpenAI,
            ChatModel = "gpt-4o-mini",
            AiApiKeyEncrypted = "ENC-OWN"
        });
        _protectorMock.Setup(p => p.Unprotect("ENC-OWN")).Returns("chave-decifrada");

        var connection = await CreateSut().ResolveAsync(AgentId);

        Assert.Equal(AiMode.Own, connection.Mode);
        Assert.Equal(AiProvider.OpenAI, connection.Provider);
        Assert.Equal(AiApiFormat.OpenAICompatible, connection.Format);
        Assert.Equal("gpt-4o-mini", connection.Model);
        Assert.Equal("chave-decifrada", connection.ApiKey);
        Assert.Equal(_catalog.OpenAI.BaseUrl, connection.BaseUrl);
        _protectorMock.Verify(p => p.Unprotect("ENC-OWN"), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ResolveAsync_ShouldThrowMissingAiKey_WhenTheOwnAgentHasNoKey(string? encrypted)
    {
        ArrangeAgent(new Agent { AiMode = AiMode.Own, AiProvider = AiProvider.OpenAI, ChatModel = "gpt-4o", AiApiKeyEncrypted = encrypted });

        await Assert.ThrowsAsync<MissingAiKeyException>(() => CreateSut().ResolveAsync(AgentId));
    }

    [Fact]
    public async Task ResolveAsync_ShouldThrowMissingAiKey_WhenTheOwnAgentHasNoProvider()
    {
        ArrangeAgent(new Agent { AiMode = AiMode.Own, AiProvider = null, ChatModel = "gpt-4o", AiApiKeyEncrypted = "ENC" });

        await Assert.ThrowsAsync<MissingAiKeyException>(() => CreateSut().ResolveAsync(AgentId));
    }

    [Fact]
    public async Task ResolveAsync_ShouldThrow_WhenTheAgentDoesNotExist()
    {
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSut().ResolveAsync(AgentId));
    }

    [Fact]
    public void ToString_ShouldNeverIncludeTheKey()
    {
        var connection = CreateSut().Own(AiProvider.OpenAI, null, null, "gpt-4o", "sk-segredo-123");

        Assert.DoesNotContain("sk-segredo-123", connection.ToString());
    }

    // ---------- URL: so o Qwen aceita URL propria ----------

    [Theory]
    [InlineData(AiProvider.OpenAI)]
    [InlineData(AiProvider.Claude)]
    public void Own_ShouldIgnoreTheCustomBaseUrl_ForProvidersOtherThanQwen(AiProvider provider)
    {
        var connection = CreateSut().Own(provider, null, "https://meu-proxy.example.com", "modelo", "k");

        Assert.Equal(_catalog.For(provider).BaseUrl, connection.BaseUrl);
    }

    [Fact]
    public void Own_ShouldUseTheCustomBaseUrl_ForQwen()
    {
        var connection = CreateSut().Own(AiProvider.Qwen, AiApiFormat.OpenAICompatible, "https://meu-qwen.example.com/v1/", "qwen-plus", "k");

        Assert.Equal("https://meu-qwen.example.com/v1", connection.BaseUrl);
    }

    [Fact]
    public void Own_ShouldLeaveThinkingToTheProviderDefault()
    {
        var connection = CreateSut().Own(AiProvider.Qwen, AiApiFormat.OpenAICompatible, null, "qwen-plus", "k");

        Assert.Null(connection.EnableThinking);
    }

    [Theory]
    [InlineData(AiApiFormat.OpenAICompatible)]
    [InlineData(AiApiFormat.AnthropicCompatible)]
    public void Own_ShouldUseTheCatalogUrlByFormat_ForQwenWithoutCustomUrl(AiApiFormat format)
    {
        var connection = CreateSut().Own(AiProvider.Qwen, format, null, "qwen-plus", "k");

        var expected = format == AiApiFormat.AnthropicCompatible
            ? _catalog.Qwen.AnthropicCompatibleUrl
            : _catalog.Qwen.OpenAICompatibleUrl;
        Assert.Equal(format, connection.Format);
        Assert.Equal(expected, connection.BaseUrl);
    }

    [Fact]
    public void Own_ShouldDefaultQwenToOpenAICompatible_WhenNoFormatIsGiven()
    {
        var connection = CreateSut().Own(AiProvider.Qwen, null, "  ", "qwen-plus", "k");

        Assert.Equal(AiApiFormat.OpenAICompatible, connection.Format);
        Assert.Equal(_catalog.Qwen.OpenAICompatibleUrl, connection.BaseUrl);
    }

    [Fact]
    public void Own_ShouldForceTheProviderFormat_ForOpenAIAndClaude()
    {
        var sut = CreateSut();

        Assert.Equal(AiApiFormat.OpenAICompatible, sut.Own(AiProvider.OpenAI, AiApiFormat.AnthropicCompatible, null, "m", "k").Format);
        Assert.Equal(AiApiFormat.AnthropicCompatible, sut.Own(AiProvider.Claude, AiApiFormat.OpenAICompatible, null, "m", "k").Format);
    }
}
