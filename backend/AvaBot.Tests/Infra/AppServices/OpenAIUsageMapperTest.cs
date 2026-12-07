using Xunit;
using AvaBot.DTO;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using OpenAI.Chat;
using OpenAI.Embeddings;

namespace AvaBot.Tests.Infra.AppServices;

public class OpenAIUsageMapperTest
{
    private static readonly AiUsageContext ChatContext =
        new() { Type = AiUsageType.Chat, Channel = AiUsageChannel.Web, ChatSessionId = 42 };

    [Fact]
    public void FromChat_ShouldMapAllTokenCountsAndContext()
    {
        var usage = OpenAIChatModelFactory.ChatTokenUsage(
            outputTokenCount: 30,
            inputTokenCount: 100,
            totalTokenCount: 130,
            outputTokenDetails: OpenAIChatModelFactory.ChatOutputTokenUsageDetails(reasoningTokenCount: 12),
            inputTokenDetails: OpenAIChatModelFactory.ChatInputTokenUsageDetails(cachedTokenCount: 64));

        var record = OpenAIUsageMapper.FromChat(7, ChatContext, "gpt-4o-mini", usage, 1500);

        Assert.Equal(7, record.AgentId);
        Assert.Equal(42, record.ChatSessionId);
        Assert.Equal(AiUsageType.Chat, record.UsageType);
        Assert.Equal(AiUsageChannel.Web, record.Channel);
        Assert.Equal("openai", record.Provider);
        Assert.Equal("gpt-4o-mini", record.Model);
        Assert.Equal("chat", record.Operation);
        Assert.Equal(100, record.InputTokens);
        Assert.Equal(30, record.OutputTokens);
        Assert.Equal(64, record.CachedInputTokens);
        Assert.Equal(12, record.ReasoningTokens);
        Assert.Equal(1500, record.DurationMs);
    }

    [Fact]
    public void FromChat_ShouldLeaveTokensNull_WhenTheProviderReportedNoUsage()
    {
        var record = OpenAIUsageMapper.FromChat(7, ChatContext, "gpt-4o", null, 10);

        Assert.Null(record.InputTokens);
        Assert.Null(record.OutputTokens);
        Assert.Null(record.CachedInputTokens);
        Assert.Null(record.ReasoningTokens);
    }

    [Fact]
    public void FromEmbedding_ShouldRecordInputAndZeroOutput()
    {
        var usage = OpenAIEmbeddingsModelFactory.EmbeddingTokenUsage(inputTokenCount: 250, totalTokenCount: 250);
        var context = new AiUsageContext { Type = AiUsageType.KnowledgeIngestion };

        var record = OpenAIUsageMapper.FromEmbedding(3, context, "text-embedding-3-small", usage, 80);

        Assert.Equal("embedding", record.Operation);
        Assert.Equal(250, record.InputTokens);
        Assert.Equal(0, record.OutputTokens);
        Assert.Null(record.Channel);
        Assert.Null(record.ChatSessionId);
    }

    [Fact]
    public void FromEmbedding_ShouldLeaveTokensNull_WhenTheProviderReportedNoUsage()
    {
        var record = OpenAIUsageMapper.FromEmbedding(3, new AiUsageContext { Type = AiUsageType.KnowledgeIngestion }, "m", null, 80);

        Assert.Null(record.InputTokens);
        Assert.Null(record.OutputTokens);
    }
}
