using System.Net;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>
/// Qualquer falha da MailerSend. A mensagem nunca traz o token nem o corpo do email.
/// </summary>
public class MailerSendException : Exception
{
    public HttpStatusCode? StatusCode { get; }
    /// <summary>Segundos a esperar antes de tentar de novo (429).</summary>
    public int? RetryAfterSeconds { get; }
    public IReadOnlyDictionary<string, List<string>> Errors { get; }

    public MailerSendException(string message, HttpStatusCode? statusCode = null, int? retryAfterSeconds = null,
        IReadOnlyDictionary<string, List<string>>? errors = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        RetryAfterSeconds = retryAfterSeconds;
        Errors = errors ?? new Dictionary<string, List<string>>();
    }

    /// <summary>Sem status (rede/timeout), 429 ou 5xx: vale tentar de novo.</summary>
    public bool IsTransient => StatusCode is null || StatusCode == (HttpStatusCode)429 || (int)StatusCode >= 500;
}
