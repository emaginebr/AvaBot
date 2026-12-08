using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services;

/// <summary>Limpeza diaria do registro de uso das funcoes do agente (feature 029, research R7): guarda 90 dias.</summary>
public class AgentFunctionLogCleanupService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AgentFunctionLogCleanupService> _logger;

    public AgentFunctionLogCleanupService(IServiceScopeFactory scopeFactory, ILogger<AgentFunctionLogCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Falha na limpeza do registro de uso das funcoes do agente: {Error}", ex.Message);
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task CleanupAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAgentFunctionLogRepository<AgentFunctionLog>>();
        var cutoff = DateTime.UtcNow.AddDays(-AgentMcpTokenService.LogRetentionDays);
        var deleted = await repository.DeleteOlderThanAsync(cutoff);

        if (deleted > 0)
            _logger.LogInformation("Registro de uso das funcoes do agente: {Count} linhas com mais de {Days} dias apagadas", deleted, AgentMcpTokenService.LogRetentionDays);
    }
}
