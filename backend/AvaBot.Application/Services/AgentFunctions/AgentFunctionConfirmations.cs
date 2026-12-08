using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Confirmacao imposta no servidor para funcoes irreversiveis no chat do painel (FR-011, research R6).
/// A primeira chamada grava uma pendencia (funcao + argumentos normalizados + rodada do usuario) e nao
/// executa. So executa numa rodada posterior (a mensagem seguinte da pessoa) com a mesma funcao e os
/// mesmos argumentos; a confirmacao e de uso unico e expira se a rodada seguinte nao a usar.
/// Estado em memoria por sessao, 10 minutos sem uso.
/// </summary>
public class AgentFunctionConfirmations
{
    private static readonly TimeSpan Expiration = TimeSpan.FromMinutes(10);

    private readonly IMemoryCache _cache;

    public AgentFunctionConfirmations(IMemoryCache cache)
    {
        _cache = cache;
    }

    private sealed class SessionState
    {
        public int Turn;
        public Pending? Pending;
    }

    private sealed record Pending(string FunctionName, string Arguments, int Turn);

    private static string Key(long sessionId) => $"agent-function-confirmation:{sessionId}";

    private SessionState GetState(long sessionId) =>
        _cache.GetOrCreate(Key(sessionId), entry =>
        {
            entry.SlidingExpiration = Expiration;
            return new SessionState();
        })!;

    /// <summary>
    /// Nova mensagem da pessoa: avanca a rodada e descarta a pendencia que nao pode mais ser confirmada
    /// (gravada antes da rodada anterior). Devolve o numero da rodada atual.
    /// </summary>
    public int BeginTurn(long sessionId)
    {
        var state = GetState(sessionId);
        lock (state)
        {
            state.Turn++;
            if (state.Pending != null && state.Pending.Turn < state.Turn - 1)
                state.Pending = null;
            return state.Turn;
        }
    }

    /// <summary>
    /// true: a pessoa confirmou numa rodada posterior (mesma funcao e argumentos); a pendencia e consumida e a
    /// funcao pode executar. false: grava (ou mantem) a pendencia desta chamada e a funcao nao executa.
    /// </summary>
    public bool TryConsume(long sessionId, int turn, string functionName, JsonElement args)
    {
        var normalized = Normalize(args);
        var state = GetState(sessionId);

        lock (state)
        {
            var pending = state.Pending;
            if (pending != null
                && pending.Turn < turn
                && pending.Turn >= turn - 1
                && pending.FunctionName == functionName
                && pending.Arguments == normalized)
            {
                state.Pending = null;
                return true;
            }

            // Pedido novo, argumentos diferentes ou a mesma rodada: so a ultima acao fica aguardando.
            state.Pending = new Pending(functionName, normalized, turn);
            return false;
        }
    }

    /// <summary>JSON canonico: propriedades em ordem alfabetica (sem diferenciar maiusculas), sem espacos.</summary>
    public static string Normalize(JsonElement args)
    {
        var builder = new StringBuilder();
        Write(builder, args);
        return builder.ToString();
    }

    private static void Write(StringBuilder builder, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                builder.Append('{');
                var first = true;
                foreach (var property in element.EnumerateObject()
                    .Where(p => p.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                    .OrderBy(p => p.Name.ToLowerInvariant(), StringComparer.Ordinal))
                {
                    if (!first) builder.Append(',');
                    first = false;
                    builder.Append(JsonSerializer.Serialize(property.Name.ToLowerInvariant())).Append(':');
                    Write(builder, property.Value);
                }
                builder.Append('}');
                break;
            case JsonValueKind.Array:
                builder.Append('[');
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    if (index++ > 0) builder.Append(',');
                    Write(builder, item);
                }
                builder.Append(']');
                break;
            case JsonValueKind.String:
                // "12" e 12 valem o mesmo argumento.
                var text = element.GetString() ?? string.Empty;
                builder.Append(long.TryParse(text, out var number) ? number.ToString() : JsonSerializer.Serialize(text));
                break;
            case JsonValueKind.Undefined:
                builder.Append("null");
                break;
            default:
                builder.Append(element.GetRawText());
                break;
        }
    }
}
