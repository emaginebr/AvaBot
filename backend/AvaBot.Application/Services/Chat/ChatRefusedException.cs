using System.Globalization;
using AvaBot.Domain.Enums;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040: pergunta (ou conversa) recusada antes de chamar a IA. Nao consome tokens e nao encerra a conversa.
/// Notify = false quando o aviso ja foi dado ao mesmo contato nesta janela (Telegram e WhatsApp).
/// </summary>
public class ChatRefusedException : Exception
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public ChatRefusalReason Reason { get; }
    public string UserMessage { get; }
    public bool Notify { get; }

    public ChatRefusedException(ChatRefusalReason reason, string userMessage, bool notify = true)
        : base($"Pergunta recusada: {reason.ToKey()}")
    {
        Reason = reason;
        UserMessage = userMessage;
        Notify = notify;
    }

    public static string MessageFor(ChatRefusalReason reason, int maxQuestionChars = 0) => reason switch
    {
        ChatRefusalReason.Rate => "Você enviou muitas perguntas seguidas. Aguarde um minuto e tente de novo.",
        ChatRefusalReason.SessionTotal => "Esta conversa atingiu o limite de perguntas. Inicie uma nova conversa mais tarde.",
        ChatRefusalReason.Size => $"Sua pergunta passou de {maxQuestionChars.ToString("N0", PtBr)} caracteres. Resuma e envie de novo.",
        ChatRefusalReason.SessionsPerOrigin => "Muitas conversas iniciadas. Tente novamente mais tarde.",
        ChatRefusalReason.Connections => "Muitas conversas abertas ao mesmo tempo. Feche alguma e tente de novo.",
        _ => "O atendimento está indisponível no momento. Tente novamente mais tarde."
    };
}
