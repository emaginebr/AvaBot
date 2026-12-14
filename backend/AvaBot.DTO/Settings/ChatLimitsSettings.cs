namespace AvaBot.DTO.Settings;

/// <summary>
/// Feature 040: limites das conversas publicas (site, widget, Telegram e WhatsApp). Mudam por configuracao, sem nova
/// versao. Zero desliga o limite (exceto o teto diario, que sempre existe).
/// </summary>
public class ChatLimitsSettings
{
    public const string SectionName = "ChatLimits";

    /// <summary>Perguntas por minuto numa conversa do site (ou por chat do Telegram e numero do WhatsApp).</summary>
    public int QuestionsPerMinutePerSession { get; set; } = 10;
    /// <summary>Total de perguntas numa conversa do site.</summary>
    public int QuestionsPerSession { get; set; } = 100;
    /// <summary>Conversas novas por hora da mesma origem, por agente.</summary>
    public int SessionsPerHourPerOrigin { get; set; } = 20;
    /// <summary>Mensagens por minuto por chat do Telegram ou numero do WhatsApp.</summary>
    public int MessagesPerMinutePerContact { get; set; } = 10;
    /// <summary>Conexoes simultaneas da conversa em tempo real por origem.</summary>
    public int ConnectionsPerOrigin { get; set; } = 5;
    /// <summary>Tamanho maximo da pergunta, em caracteres (todos os canais, inclusive o painel).</summary>
    public int MaxQuestionChars { get; set; } = 2000;
    /// <summary>Tamanho maximo de uma mensagem recebida pela conversa em tempo real, em bytes.</summary>
    public int MaxFrameBytes { get; set; } = 16384;
    /// <summary>Teto diario padrao do canal publico, em % da cota mensal de tokens do plano.</summary>
    public int DefaultDailyCapPercent { get; set; } = 10;
    /// <summary>
    /// Base do teto diario para planos sem cota mensal de tokens (Gratuito e Basic): a cota do Pro. Sem ela, o teto
    /// desses planos seria zero e o canal publico ficaria fechado.
    /// </summary>
    public long CapBaseTokensWithoutPlanQuota { get; set; } = 1_000_000;
}
