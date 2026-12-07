using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.DTO.MailerSend;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Application.Services.Email;

/// <summary>
/// Monta e envia um email pela MailerSend. Sem token, o envio fica desligado (research R7). Os logs
/// trazem o tipo, o id do usuario (ou o email mascarado), o resultado e o x-message-id; nunca o link,
/// o token nem o corpo (research R9).
/// </summary>
public class EmailDispatcher
{
    public const int DefaultMaxAttempts = 3;
    private const int DefaultRetrySeconds = 5;
    private const int MaxRetrySeconds = 60;

    private readonly IMailerSendAppService _mailerSend;
    private readonly EmailTemplateRenderer _renderer;
    private readonly MailerSendSettings _settings;
    private readonly ILogger<EmailDispatcher> _logger;

    public EmailDispatcher(
        IMailerSendAppService mailerSend,
        EmailTemplateRenderer renderer,
        IOptions<MailerSendSettings> settings,
        ILogger<EmailDispatcher> logger)
    {
        _mailerSend = mailerSend;
        _renderer = renderer;
        _settings = settings.Value;
        _logger = logger;
    }

    /// <summary>Uma tentativa. Nunca lanca: qualquer falha vira Failed.</summary>
    public async Task<EmailSendOutcome> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        try
        {
            return await TrySendOnceAsync(message, cancellationToken);
        }
        catch (MailerSendException ex)
        {
            LogFailure(message, ex);
            return EmailSendOutcome.Failed;
        }
    }

    /// <summary>
    /// Ate maxAttempts tentativas em falha transitoria (429, 5xx, timeout), esperando retry-after
    /// (no maximo 60 s) ou 5 s. 401, 403, 422 e erro de modelo nao se repetem.
    /// </summary>
    public async Task<EmailSendOutcome> DeliverAsync(EmailMessage message, int maxAttempts,
        Func<TimeSpan, CancellationToken, Task> delay, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await TrySendOnceAsync(message, cancellationToken);
            }
            catch (MailerSendException ex) when (ex.IsTransient && attempt < maxAttempts)
            {
                var wait = TimeSpan.FromSeconds(Math.Clamp(ex.RetryAfterSeconds ?? DefaultRetrySeconds, 1, MaxRetrySeconds));
                _logger.LogWarning("Falha transitória no envio de email ({Template}, {Recipient}, status={Status}); tentativa {Attempt} de {Max}, nova tentativa em {Seconds}s",
                    message.Template, Recipient(message), (int?)ex.StatusCode, attempt, maxAttempts, wait.TotalSeconds);
                await delay(wait, cancellationToken);
            }
            catch (MailerSendException ex)
            {
                LogFailure(message, ex);
                return EmailSendOutcome.Failed;
            }
        }
    }

    private async Task<EmailSendOutcome> TrySendOnceAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (!_settings.IsEnabled)
        {
            _logger.LogInformation("email não enviado: envio desligado ({Template}, {Recipient})",
                message.Template, Recipient(message));
            return EmailSendOutcome.Disabled;
        }

        RenderedEmail rendered;
        try
        {
            rendered = _renderer.Render(message.Template, message.Fields);
        }
        catch (EmailTemplateException ex)
        {
            _logger.LogError("Email não enviado: erro no modelo ({Template}, {Recipient}): {Error}",
                message.Template, Recipient(message), ex.Message);
            return EmailSendOutcome.Failed;
        }

        var email = new MailerSendEmailInfo
        {
            From = new MailerSendRecipientInfo { Email = _settings.FromEmail, Name = NullIfEmpty(_settings.FromName) },
            To = new List<MailerSendRecipientInfo>
            {
                new() { Email = message.ToEmail, Name = SafeName(message.ToName) }
            },
            ReplyTo = string.IsNullOrWhiteSpace(_settings.ReplyToEmail)
                ? null
                : new MailerSendRecipientInfo { Email = _settings.ReplyToEmail.Trim() },
            Subject = rendered.Subject,
            Html = rendered.Html,
            Text = rendered.Text
        };

        var result = await _mailerSend.SendAsync(email, cancellationToken);
        if (result.AllSuppressed)
        {
            _logger.LogWarning("Email não enviado: destinatário suprimido na MailerSend ({Template}, {Recipient})",
                message.Template, Recipient(message));
            return EmailSendOutcome.Failed;
        }

        _logger.LogInformation("Email enviado ({Template}, {Recipient}, messageId={MessageId})",
            message.Template, Recipient(message), result.MessageId);
        return EmailSendOutcome.Sent;
    }

    private void LogFailure(EmailMessage message, MailerSendException ex)
    {
        _logger.LogWarning("Email não enviado ({Template}, {Recipient}, status={Status}, transitória={Transient}): {Error}",
            message.Template, Recipient(message), (int?)ex.StatusCode, ex.IsTransient, ex.Message);
    }

    private static string Recipient(EmailMessage message) =>
        message.UserId is { } id ? $"userId={id}" : $"email={EmailFormatting.MaskEmail(message.ToEmail)}";

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // A MailerSend recusa "<" e ">" no nome (422); sem nome, o email segue so com o endereco.
    private static string? SafeName(string? name)
    {
        var clean = NullIfEmpty(name)?.Replace("<", string.Empty).Replace(">", string.Empty)
            .Replace("\r", " ").Replace("\n", " ").Trim();
        return string.IsNullOrEmpty(clean) ? null : clean;
    }
}
