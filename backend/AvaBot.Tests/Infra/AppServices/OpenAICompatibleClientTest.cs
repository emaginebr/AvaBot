using System.ClientModel.Primitives;
using System.Text.Json;
using Xunit;
using AvaBot.DTO;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using OpenAI.Chat;

namespace AvaBot.Tests.Infra.AppServices;

public class OpenAICompatibleClientTest
{
    private static AiConnection Connection(bool? enableThinking) => new()
    {
        Mode = AiMode.AvaBot,
        Provider = AiProvider.Qwen,
        Format = AiApiFormat.OpenAICompatible,
        Model = "qwen3.7-plus",
        ApiKey = "k",
        EnableThinking = enableThinking
    };

    private static JsonElement Serialize(ChatCompletionOptions options) =>
        JsonDocument.Parse(ModelReaderWriter.Write(options).ToString()).RootElement;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithThinking_ShouldSendEnableThinking_WhenTheConnectionDefinesIt(bool enabled)
    {
        var options = OpenAICompatibleClient.WithThinking(null, Connection(enabled));

        Assert.NotNull(options);
        Assert.Equal(enabled, Serialize(options!).GetProperty("enable_thinking").GetBoolean());
    }

    [Fact]
    public void WithThinking_ShouldKeepTheToolsAlreadyInTheOptions()
    {
        var options = new ChatCompletionOptions();
        options.Tools.Add(ChatTool.CreateFunctionTool("f", "d", BinaryData.FromString("{\"type\":\"object\",\"properties\":{}}")));

        var json = Serialize(OpenAICompatibleClient.WithThinking(options, Connection(false))!);

        Assert.False(json.GetProperty("enable_thinking").GetBoolean());
        Assert.Equal(1, json.GetProperty("tools").GetArrayLength());
    }

    [Fact]
    public void WithThinking_ShouldChangeNothing_WhenTheConnectionLeavesItToTheProvider()
    {
        Assert.Null(OpenAICompatibleClient.WithThinking(null, Connection(null)));

        var options = new ChatCompletionOptions();
        var json = Serialize(OpenAICompatibleClient.WithThinking(options, Connection(null))!);
        Assert.False(json.TryGetProperty("enable_thinking", out _));
    }
}
