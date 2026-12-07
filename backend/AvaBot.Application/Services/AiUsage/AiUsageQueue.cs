using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Application.Services.AiUsage;

/// <summary>
/// Fila em memoria dos registros de consumo (feature 026, research R4): a conversa so enfileira e
/// o AiUsageWriterBackgroundService grava em lote. Cheia, o registro e descartado com aviso.
/// Registros na fila se perdem num reinicio da API.
/// </summary>
public class AiUsageQueue : IAiUsageRecorder<AiUsageRecord>
{
    public const int Capacity = 10_000;

    private readonly Channel<AiUsageRecord> _channel;
    private readonly ILogger<AiUsageQueue> _logger;

    public AiUsageQueue(ILogger<AiUsageQueue> logger) : this(logger, Capacity) { }

    public AiUsageQueue(ILogger<AiUsageQueue> logger, int capacity)
    {
        _logger = logger;
        _channel = Channel.CreateBounded<AiUsageRecord>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ChannelReader<AiUsageRecord> Reader => _channel.Reader;

    public void Record(AiUsageRecord record)
    {
        try
        {
            if (_channel.Writer.TryWrite(record))
                return;

            _logger.LogWarning("Consumo de IA descartado: fila cheia (agentId={AgentId}, tipo={Type})",
                record.AgentId, record.UsageType);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Consumo de IA descartado: {Error}", ex.GetType().Name);
        }
    }
}
