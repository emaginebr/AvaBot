using OpenAI.Chat;
using Xunit;
using AvaBot.Infra.AppServices;

namespace AvaBot.Tests.Infra.AppServices;

/// <summary>Feature 040 (FR-015): o mesmo teto de resposta por rodada em todos os provedores.</summary>
public class AiOutputLimitTest
{
    [Fact]
    public void WithOutputLimit_ShouldCreateOptions_WhenThereAreNone() =>
        Assert.Equal(AiLimits.MaxOutputTokens, OpenAICompatibleClient.WithOutputLimit(null).MaxOutputTokenCount);

    [Fact]
    public void WithOutputLimit_ShouldKeepTheTools_OfExistingOptions()
    {
        var options = new ChatCompletionOptions { ToolChoice = ChatToolChoice.CreateNoneChoice() };

        var limited = OpenAICompatibleClient.WithOutputLimit(options);

        Assert.Same(options, limited);
        Assert.Equal(4096, limited.MaxOutputTokenCount);
        Assert.NotNull(limited.ToolChoice);
    }

    [Fact]
    public void Anthropic_ShouldUseTheSameLimit() =>
        Assert.Equal(AiLimits.MaxOutputTokens, AnthropicCompatibleClient.MaxOutputTokens);
}
