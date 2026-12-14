namespace AvaBot.Domain.Enums;

/// <summary>Feature 040: motivo de uma pergunta (ou conexao) recusada antes de chamar a IA.</summary>
public enum ChatRefusalReason
{
    /// <summary>Perguntas demais por minuto na sessao, no chat do Telegram ou no numero do WhatsApp.</summary>
    Rate,
    /// <summary>A conversa do site chegou ao total de perguntas por sessao.</summary>
    SessionTotal,
    /// <summary>Pergunta acima do tamanho maximo.</summary>
    Size,
    /// <summary>Teto diario do canal publico atingido.</summary>
    DailyCap,
    /// <summary>Saldo de tokens esgotado.</summary>
    Balance,
    /// <summary>Conversas novas demais da mesma origem.</summary>
    SessionsPerOrigin,
    /// <summary>Conexoes simultaneas demais da mesma origem.</summary>
    Connections
}

public static class ChatRefusalReasonExtensions
{
    public static string ToKey(this ChatRefusalReason reason) => reason switch
    {
        ChatRefusalReason.Rate => "rate",
        ChatRefusalReason.SessionTotal => "session_total",
        ChatRefusalReason.Size => "size",
        ChatRefusalReason.DailyCap => "daily_cap",
        ChatRefusalReason.Balance => "balance",
        ChatRefusalReason.SessionsPerOrigin => "sessions_per_origin",
        _ => "connections"
    };
}
