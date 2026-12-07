using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.Email;

/// <summary>
/// Consome a EmailQueue e envia cada email num escopo proprio, com ate 3 tentativas em falha
/// transitoria (research R3). Uma falha nunca derruba o loop.
/// </summary>
public class EmailDispatchBackgroundService : BackgroundService
{
    private readonly EmailQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailDispatchBackgroundService> _logger;

    public EmailDispatchBackgroundService(
        EmailQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<EmailDispatchBackgroundService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var dispatcher = scope.ServiceProvider.GetRequiredService<EmailDispatcher>();
                    await dispatcher.DeliverAsync(message, EmailDispatcher.DefaultMaxAttempts, Task.Delay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError("Erro inesperado no envio de email ({Template}, userId={UserId}): {Error}",
                        message.Template, message.UserId, ex.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // desligando
        }
    }
}
