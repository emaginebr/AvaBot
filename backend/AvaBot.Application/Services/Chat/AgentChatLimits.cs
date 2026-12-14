using Microsoft.Extensions.Options;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 041: limites do atendimento de um agente. Cada um tem valor proprio opcional no agente (nulo = padrao de
/// ChatLimits) e uma faixa fixa: nao da para desligar nem passar do maximo. Fonte unica das faixas para o validador,
/// o servico, o limitador e o MCP.
/// </summary>
public sealed class AgentChatLimits
{
    public const string QuestionsPerMinute = "questions_per_minute";
    public const string QuestionsPerSession = "questions_per_session";
    public const string SessionsPerHourPerOrigin = "sessions_per_hour_per_origin";
    public const string ConnectionsPerOrigin = "connections_per_origin";
    public const string MessagesPerMinutePerContact = "messages_per_minute_per_contact";

    /// <summary>Faixa e acesso de cada limite, na ordem da tela.</summary>
    public sealed record Definition(
        string Key, string Label, int Min, int Max,
        Func<Agent, short?> Get, Action<Agent, short?> Set, Func<ChatLimitsSettings, int> Default);

    public static readonly IReadOnlyList<Definition> Definitions = new Definition[]
    {
        new(QuestionsPerMinute, "Perguntas por minuto, por conversa", 1, 60, a => a.QuestionsPerMinute, (a, v) => a.QuestionsPerMinute = v, s => s.QuestionsPerMinutePerSession),
        new(QuestionsPerSession, "Perguntas por conversa", 10, 1000, a => a.QuestionsPerSession, (a, v) => a.QuestionsPerSession = v, s => s.QuestionsPerSession),
        new(SessionsPerHourPerOrigin, "Conversas novas por hora, da mesma origem", 1, 500, a => a.SessionsPerHourPerOrigin, (a, v) => a.SessionsPerHourPerOrigin = v, s => s.SessionsPerHourPerOrigin),
        new(ConnectionsPerOrigin, "Conexões ao mesmo tempo, da mesma origem", 1, 50, a => a.ConnectionsPerOrigin, (a, v) => a.ConnectionsPerOrigin = v, s => s.ConnectionsPerOrigin),
        new(MessagesPerMinutePerContact, "Mensagens por minuto, por contato", 1, 60, a => a.MessagesPerMinutePerContact, (a, v) => a.MessagesPerMinutePerContact = v, s => s.MessagesPerMinutePerContact),
    };

    public static Definition Find(string key) => Definitions.First(d => d.Key == key);

    public static string RangeMessage(Definition d) => $"{d.Label}: informe um valor entre {d.Min} e {d.Max}.";

    private readonly ChatLimitsSettings _settings;

    public AgentChatLimits(IOptions<ChatLimitsSettings> options)
    {
        _settings = options.Value;
    }

    /// <summary>Valor em uso do limite para o agente (proprio ou padrao).</summary>
    public int ValueFor(Agent agent, string key)
    {
        var definition = Find(key);
        return definition.Get(agent) ?? definition.Default(_settings);
    }

    /// <summary>Os 5 limites do agente, para o painel e o MCP.</summary>
    public List<ChatLimitInfo> Describe(Agent agent) => Definitions
        .Select(d => new ChatLimitInfo
        {
            Key = d.Key,
            Value = d.Get(agent) ?? d.Default(_settings),
            IsDefault = d.Get(agent) == null,
            DefaultValue = d.Default(_settings),
            Min = d.Min,
            Max = d.Max
        })
        .ToList();
}
