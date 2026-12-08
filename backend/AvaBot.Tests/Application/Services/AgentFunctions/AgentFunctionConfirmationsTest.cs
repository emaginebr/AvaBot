using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using AvaBot.Application.Services.AgentFunctions;

namespace AvaBot.Tests.Application.Services.AgentFunctions;

/// <summary>
/// Confirmacao imposta no servidor para funcoes irreversiveis no chat do painel (FR-011, research R6): so
/// executa numa rodada posterior da pessoa, com a mesma funcao e os mesmos argumentos, uma unica vez.
/// </summary>
public class AgentFunctionConfirmationsTest
{
    private const long SessionId = 40;
    private const string Remove = "remover_documento";
    private readonly AgentFunctionConfirmations _sut = new(new MemoryCache(new MemoryCacheOptions()));

    private static JsonElement Args(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void FirstCall_ShouldAskForConfirmation()
    {
        var turn = _sut.BeginTurn(SessionId);

        Assert.False(_sut.TryConsume(SessionId, turn, Remove, Args("{\"knowledgeFileId\":5}")));
    }

    [Fact]
    public void SameTurn_ShouldNeverExecute_EvenIfTheModelCallsAgain()
    {
        var turn = _sut.BeginTurn(SessionId);

        Assert.False(_sut.TryConsume(SessionId, turn, Remove, Args("{\"knowledgeFileId\":5}")));
        Assert.False(_sut.TryConsume(SessionId, turn, Remove, Args("{\"knowledgeFileId\":5}")));
        Assert.False(_sut.TryConsume(SessionId, turn, Remove, Args("{\"knowledgeFileId\":5}")));
    }

    [Fact]
    public void NextTurn_WithTheSameFunctionAndArguments_ShouldExecute()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, Remove, Args("{\"knowledgeFileId\":5}"));

        var second = _sut.BeginTurn(SessionId);

        Assert.True(_sut.TryConsume(SessionId, second, Remove, Args("{\"knowledgeFileId\":5}")));
    }

    [Fact]
    public void NextTurn_ShouldTreatEquivalentArguments_AsTheSame()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, "remover_contato_whatsapp", Args("{\"contactId\":5,\"motivo\":null}"));

        var second = _sut.BeginTurn(SessionId);

        // Ordem, maiusculas no nome, numero como texto e null omitido nao mudam a acao.
        Assert.True(_sut.TryConsume(SessionId, second, "remover_contato_whatsapp", Args("{ \"ContactId\": \"5\" }")));
    }

    [Fact]
    public void NextTurn_WithDifferentArguments_ShouldNotExecute()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, Remove, Args("{\"knowledgeFileId\":5}"));

        var second = _sut.BeginTurn(SessionId);

        Assert.False(_sut.TryConsume(SessionId, second, Remove, Args("{\"knowledgeFileId\":6}")));
    }

    [Fact]
    public void NextTurn_WithAnotherFunction_ShouldNotExecute()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, Remove, Args("{\"id\":5}"));

        var second = _sut.BeginTurn(SessionId);

        Assert.False(_sut.TryConsume(SessionId, second, "desvincular_dataset_powerbi", Args("{\"id\":5}")));
    }

    [Fact]
    public void Confirmation_ShouldBeSingleUse()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, Remove, Args("{\"knowledgeFileId\":5}"));
        var second = _sut.BeginTurn(SessionId);

        Assert.True(_sut.TryConsume(SessionId, second, Remove, Args("{\"knowledgeFileId\":5}")));
        // Uma segunda chamada igual na mesma rodada volta a pedir confirmacao.
        Assert.False(_sut.TryConsume(SessionId, second, Remove, Args("{\"knowledgeFileId\":5}")));
    }

    [Fact]
    public void Pending_ShouldExpire_WhenTheFollowingTurnDoesNotUseIt()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, Remove, Args("{\"knowledgeFileId\":5}"));

        _sut.BeginTurn(SessionId);            // a pessoa mudou de assunto
        var third = _sut.BeginTurn(SessionId);

        Assert.False(_sut.TryConsume(SessionId, third, Remove, Args("{\"knowledgeFileId\":5}")));
    }

    [Fact]
    public void ANewRequest_ShouldReplaceThePendingOne()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, Remove, Args("{\"knowledgeFileId\":5}"));
        _sut.TryConsume(SessionId, first, Remove, Args("{\"knowledgeFileId\":6}"));

        var second = _sut.BeginTurn(SessionId);

        Assert.False(_sut.TryConsume(SessionId, second, Remove, Args("{\"knowledgeFileId\":5}")));
    }

    [Fact]
    public void Sessions_ShouldNotShareConfirmations()
    {
        var first = _sut.BeginTurn(SessionId);
        _sut.TryConsume(SessionId, first, Remove, Args("{\"knowledgeFileId\":5}"));

        _sut.BeginTurn(SessionId);
        var other = _sut.BeginTurn(41);
        other = _sut.BeginTurn(41);

        Assert.False(_sut.TryConsume(41, other, Remove, Args("{\"knowledgeFileId\":5}")));
    }

    [Fact]
    public void BeginTurn_ShouldIncreasePerSession()
    {
        Assert.Equal(1, _sut.BeginTurn(SessionId));
        Assert.Equal(2, _sut.BeginTurn(SessionId));
        Assert.Equal(1, _sut.BeginTurn(41));
    }

    [Fact]
    public void Normalize_ShouldSortPropertiesIgnoreNullsAndUnifyNumbers()
    {
        Assert.Equal(
            AgentFunctionConfirmations.Normalize(Args("{\"b\":[1,\"x\"],\"A\":\"7\",\"c\":null}")),
            AgentFunctionConfirmations.Normalize(Args("{\"a\":7,\"B\":[1,\"x\"]}")));
        Assert.NotEqual(
            AgentFunctionConfirmations.Normalize(Args("{\"a\":\"sete\"}")),
            AgentFunctionConfirmations.Normalize(Args("{\"a\":\"oito\"}")));
    }
}
