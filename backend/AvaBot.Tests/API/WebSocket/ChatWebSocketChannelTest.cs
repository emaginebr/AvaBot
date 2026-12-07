using Xunit;
using AvaBot.API.WebSocket;
using AvaBot.DTO;

namespace AvaBot.Tests.API.WebSocket;

/// <summary>Canal da sessão do chat (feature 027, T054): o painel usa "panel".</summary>
public class ChatWebSocketChannelTest
{
    [Theory]
    [InlineData("panel", AiUsageChannel.Panel)]
    [InlineData(" Panel ", AiUsageChannel.Panel)]
    [InlineData("widget", AiUsageChannel.Widget)]
    [InlineData("web", AiUsageChannel.Web)]
    [InlineData(null, AiUsageChannel.Web)]
    [InlineData("", AiUsageChannel.Web)]
    [InlineData("telegram", AiUsageChannel.Web)]
    public void ParseChannel_ShouldMapTheQueryValue(string? value, AiUsageChannel expected) =>
        Assert.Equal(expected, ChatWebSocketHandler.ParseChannel(value));
}
