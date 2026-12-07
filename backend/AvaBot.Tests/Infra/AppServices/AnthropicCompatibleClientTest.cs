using System.Text.Json;
using Xunit;
using Anthropic.Models.Messages;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.Infra.AppServices;

public class AnthropicCompatibleClientTest
{
    private static ChatCompletionMessage Msg(string role, string content) => new() { Role = role, Content = content };

    /// <summary>Papel e texto de uma mensagem do SDK, lidos do JSON que vai para a API.</summary>
    private static (string Role, string Text) Read(MessageParam message)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(message));
        var root = doc.RootElement;
        var content = root.GetProperty("content");
        var text = content.ValueKind == JsonValueKind.String
            ? content.GetString()!
            : string.Concat(content.EnumerateArray().Select(b => b.GetProperty("text").GetString()));
        return (root.GetProperty("role").GetString()!, text);
    }

    [Fact]
    public void BuildMessages_ShouldMoveSystemMessagesToTheSystemPrompt()
    {
        var (system, messages) = AnthropicCompatibleClient.BuildMessages("Prompt base", new List<ChatCompletionMessage>
        {
            Msg("user", "Oi"),
            Msg("system", "CONTEXTO: horario 8h-18h"),
            Msg("assistant", "Ola!")
        });

        Assert.Equal("Prompt base\n\nCONTEXTO: horario 8h-18h", system);
        Assert.Equal(new[] { "user", "assistant" }, messages.Select(m => Read(m).Role));
        Assert.DoesNotContain(messages, m => Read(m).Text.Contains("CONTEXTO"));
    }

    [Fact]
    public void BuildMessages_ShouldMergeConsecutiveTurnsOfTheSameRole()
    {
        var (_, messages) = AnthropicCompatibleClient.BuildMessages("p", new List<ChatCompletionMessage>
        {
            Msg("user", "Primeira"),
            Msg("user", "Segunda"),
            Msg("assistant", "Resposta"),
            Msg("system", "nota"),
            Msg("assistant", "Complemento"),
            Msg("user", "Ultima")
        });

        var read = messages.Select(Read).ToList();
        Assert.Equal(new[] { "user", "assistant", "user" }, read.Select(r => r.Role));
        Assert.Equal("Primeira\n\nSegunda", read[0].Text);
        Assert.Equal("Resposta\n\nComplemento", read[1].Text);
        Assert.Equal("Ultima", read[2].Text);
    }

    [Fact]
    public void BuildMessages_ShouldDropLeadingAssistantTurns()
    {
        var (_, messages) = AnthropicCompatibleClient.BuildMessages("p", new List<ChatCompletionMessage>
        {
            Msg("assistant", "Ola, sou o assistente."),
            Msg("user", "Quero saber o horario")
        });

        var single = Assert.Single(messages);
        Assert.Equal(("user", "Quero saber o horario"), Read(single));
    }

    [Fact]
    public void BuildMessages_ShouldSkipEmptyContentAndUnknownRoles()
    {
        var (system, messages) = AnthropicCompatibleClient.BuildMessages("p", new List<ChatCompletionMessage>
        {
            Msg("user", "Oi"),
            Msg("assistant", "   "),
            Msg("tool", "{}"),
            Msg("user", "Tudo bem?")
        });

        Assert.Equal("p", system);
        var single = Assert.Single(messages);
        Assert.Equal(("user", "Oi\n\nTudo bem?"), Read(single));
    }
}
