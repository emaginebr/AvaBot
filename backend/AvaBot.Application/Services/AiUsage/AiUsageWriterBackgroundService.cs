using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.AiUsage;

/// <summary>
/// Esvazia a AiUsageQueue em lotes de ate <see cref="BatchSize"/> registros, cada lote num escopo
/// proprio com um SaveChanges (research R4). Lote com falha e logado e descartado: a fila nao trava.
/// </summary>
public class AiUsageWriterBackgroundService : BackgroundService
{
    public const int BatchSize = 200;

    private readonly AiUsageQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AiUsageWriterBackgroundService> _logger;

    public AiUsageWriterBackgroundService(
        AiUsageQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<AiUsageWriterBackgroundService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await _queue.Reader.WaitToReadAsync(stoppingToken))
            {
                while (await WriteAvailableAsync() > 0) { }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // desligando: grava o que ja estava na fila
            while (await WriteAvailableAsync() > 0) { }
        }
    }

    /// <summary>Grava um lote com o que ja esta na fila; devolve quantos registros leu.</summary>
    public async Task<int> WriteAvailableAsync()
    {
        var batch = new List<AiUsageRecord>(BatchSize);
        while (batch.Count < BatchSize && _queue.Reader.TryRead(out var record))
            batch.Add(record);

        if (batch.Count == 0)
            return 0;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IAiUsageRepository<AiUsageRecord>>();
            await repository.CreateManyAsync(batch);
        }
        catch (Exception ex)
        {
            _logger.LogError("Falha ao gravar {Count} registro(s) de consumo de IA: {Error}",
                batch.Count, ex.GetType().Name);
        }

        return batch.Count;
    }
}
