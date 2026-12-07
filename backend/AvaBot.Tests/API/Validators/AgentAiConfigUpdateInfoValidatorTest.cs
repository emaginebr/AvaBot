using Xunit;
using AvaBot.API.Validators;
using AvaBot.DTO;

namespace AvaBot.Tests.API.Validators;

public class AgentAiConfigUpdateInfoValidatorTest
{
    private readonly AgentAiConfigUpdateInfoValidator _sut = new();

    [Fact]
    public void Validate_ShouldPass_ForAnEmptyUpdate()
    {
        Assert.True(_sut.Validate(new AgentAiConfigUpdateInfo()).IsValid);
    }

    [Fact]
    public void Validate_ShouldPass_ForAValidOwnQwenConfiguration()
    {
        var info = new AgentAiConfigUpdateInfo
        {
            SystemPrompt = "Voce atende a loja.",
            Mode = "own",
            Provider = "qwen",
            Model = "qwen-plus",
            ApiFormat = "anthropic",
            BaseUrl = "https://meu-qwen.example.com/apps/anthropic",
            ApiKey = "sk-teste"
        };

        Assert.True(_sut.Validate(info).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldFail_WhenThePromptIsBlank(string prompt)
    {
        var result = _sut.Validate(new AgentAiConfigUpdateInfo { SystemPrompt = prompt });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "SystemPrompt" && e.ErrorMessage == AgentAiConfigUpdateInfoValidator.SystemPromptMessage);
    }

    [Fact]
    public void Validate_ShouldFail_WhenThePromptExceeds20000Characters()
    {
        var result = _sut.Validate(new AgentAiConfigUpdateInfo { SystemPrompt = new string('a', 20_001) });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "SystemPrompt");
    }

    [Fact]
    public void Validate_ShouldPass_WhenThePromptHasExactly20000Characters()
    {
        Assert.True(_sut.Validate(new AgentAiConfigUpdateInfo { SystemPrompt = new string('a', 20_000) }).IsValid);
    }

    [Fact]
    public void Validate_ShouldFail_WhenTheModeIsUnknown()
    {
        var result = _sut.Validate(new AgentAiConfigUpdateInfo { Mode = "gratis" });

        Assert.Contains(result.Errors, e => e.PropertyName == "Mode");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("gemini")]
    public void Validate_ShouldFail_WhenTheProviderIsMissingInOwnMode(string? provider)
    {
        var result = _sut.Validate(new AgentAiConfigUpdateInfo { Mode = "own", Provider = provider, Model = "m" });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Provider" && e.ErrorMessage == "Escolha o provedor.");
    }

    [Fact]
    public void Validate_ShouldNotRequireTheProvider_InAvaBotMode()
    {
        Assert.True(_sut.Validate(new AgentAiConfigUpdateInfo { Mode = "avabot" }).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("grpc")]
    public void Validate_ShouldFail_WhenQwenHasNoApiFormat(string? format)
    {
        var result = _sut.Validate(new AgentAiConfigUpdateInfo { Mode = "own", Provider = "qwen", Model = "qwen-plus", ApiFormat = format });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "ApiFormat" && e.ErrorMessage == "Escolha o tipo de URL do Qwen.");
    }

    [Fact]
    public void Validate_ShouldNotRequireTheApiFormat_ForOpenAI()
    {
        Assert.True(_sut.Validate(new AgentAiConfigUpdateInfo { Mode = "own", Provider = "openai", Model = "gpt-4o" }).IsValid);
    }

    [Theory]
    [InlineData("http://meu-qwen.example.com")]
    [InlineData("ftp://meu-qwen.example.com")]
    [InlineData("meu-qwen.example.com")]
    [InlineData("nao e url")]
    public void Validate_ShouldFail_WhenTheBaseUrlIsNotHttps(string url)
    {
        var result = _sut.Validate(new AgentAiConfigUpdateInfo { Mode = "own", Provider = "qwen", ApiFormat = "openai", BaseUrl = url });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "BaseUrl" && e.ErrorMessage == "Informe uma URL https válida.");
    }

    [Fact]
    public void Validate_ShouldFail_WhenTheKeyIsTooLong()
    {
        var result = _sut.Validate(new AgentAiConfigUpdateInfo { ApiKey = new string('k', 501) });

        Assert.Contains(result.Errors, e => e.PropertyName == "ApiKey");
    }
}
