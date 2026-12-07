using Xunit;
using AvaBot.DTO;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.Infra.AppServices;

// Feature 027: substitui o OpenAIUsageMapperTest. O usage vem por rodada (AiRoundUsage), de qualquer provedor.
public class AiUsageMapperTest
{
    private static readonly AiUsageContext ChatContext =
        new() { Type = AiUsageType.Chat, Channel = AiUsageChannel.Web, ChatSessionId = 42 };

    private static AiConnection Connection(string model = "qwen-plus", AiMode mode = AiMode.AvaBot, AiProvider provider = AiProvider.Qwen) => new()
    {
        Mode = mode,
        Provider = provider,
        Format = AiApiFormat.OpenAICompatible,
        BaseUrl = "https://example.test/v1",
        Model = model,
        ApiKey = "chave-de-teste"
    };

    [Fact]
    public void FromRound_ShouldMapAllTokenCountsContextAndConnection()
    {
        var round = new AiRoundUsage
        {
            InputTokens = 100,
            OutputTokens = 30,
            CachedInputTokens = 64,
            ReasoningTokens = 12,
            DurationMs = 1500
        };

        var record = AiUsageMapper.FromRound(7, ChatContext, Connection(), round);

        Assert.Equal(7, record.AgentId);
        Assert.Equal(42, record.ChatSessionId);
        Assert.Equal(AiUsageType.Chat, record.UsageType);
        Assert.Equal(AiUsageChannel.Web, record.Channel);
        Assert.Equal(AiMode.AvaBot, record.AiMode);
        Assert.Equal("qwen", record.Provider);
        Assert.Equal("qwen-plus", record.Model);
        Assert.Equal(AiUsageMapper.ChatOperation, record.Operation);
        Assert.Equal(100, record.InputTokens);
        Assert.Equal(30, record.OutputTokens);
        Assert.Equal(64, record.CachedInputTokens);
        Assert.Equal(12, record.ReasoningTokens);
        Assert.Equal(1500, record.DurationMs);
    }

    [Fact]
    public void FromRound_ShouldUseTheOwnModeAndProvider_WhenTheConnectionIsOwn()
    {
        var record = AiUsageMapper.FromRound(7, ChatContext, Connection("claude-sonnet", AiMode.Own, AiProvider.Claude), new AiRoundUsage());

        Assert.Equal(AiMode.Own, record.AiMode);
        Assert.Equal("claude", record.Provider);
    }

    [Fact]
    public void FromRound_ShouldLeaveTokensNull_WhenTheProviderReportedNoUsage()
    {
        var record = AiUsageMapper.FromRound(7, ChatContext, Connection(), new AiRoundUsage { DurationMs = 10 });

        Assert.Null(record.InputTokens);
        Assert.Null(record.OutputTokens);
        Assert.Null(record.CachedInputTokens);
        Assert.Null(record.ReasoningTokens);
    }

    [Fact]
    public void FromRound_ShouldTruncateTheModelTo120Characters()
    {
        var record = AiUsageMapper.FromRound(7, ChatContext, Connection(new string('m', 200)), new AiRoundUsage());

        Assert.Equal(120, record.Model.Length);
    }

    [Fact]
    public void FromRound_ShouldClampTheDurationToIntMax()
    {
        var record = AiUsageMapper.FromRound(7, ChatContext, Connection(), new AiRoundUsage { DurationMs = long.MaxValue });

        Assert.Equal(int.MaxValue, record.DurationMs);
    }

    [Theory]
    [InlineData(100, 30, 130)]
    [InlineData(null, 30, 30)]
    [InlineData(100, null, 100)]
    [InlineData(null, null, 0)]
    public void BillableTokens_ShouldSumInputAndOutput_CountingNullAsZero(int? input, int? output, long expected)
    {
        var tokens = AiUsageMapper.BillableTokens(new AiRoundUsage { InputTokens = input, OutputTokens = output });

        Assert.Equal(expected, tokens);
    }
}
