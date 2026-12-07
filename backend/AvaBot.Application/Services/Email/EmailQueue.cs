using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.Email;

/// <summary>
/// Fila em memoria dos emails enviados em segundo plano (research R3). Limitada: cheia, o email e
/// descartado com aviso no log e a acao principal segue. Emails na fila se perdem num reinicio.
/// </summary>
public class EmailQueue
{
    public const int Capacity = 1000;

    private readonly Channel<EmailMessage> _channel;
    private readonly ILogger<EmailQueue> _logger;

    public EmailQueue(ILogger<EmailQueue> logger) : this(logger, Capacity) { }

    public EmailQueue(ILogger<EmailQueue> logger, int capacity)
    {
        _logger = logger;
        _channel = Channel.CreateBounded<EmailMessage>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ChannelReader<EmailMessage> Reader => _channel.Reader;

    /// <summary>Nunca bloqueia nem lanca: devolve false quando a fila esta cheia.</summary>
    public bool TryEnqueue(EmailMessage message)
    {
        if (_channel.Writer.TryWrite(message))
            return true;

        _logger.LogWarning("Email descartado: fila cheia ({Template}, userId={UserId})", message.Template, message.UserId);
        return false;
    }
}
