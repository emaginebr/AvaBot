using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040 (FR-021): e-mails ao dono quando o saldo fica baixo, acaba ou o teto diario e atingido, no maximo um de
/// cada por dia (marca atomica no banco). Nunca lanca.
/// </summary>
public class ChatAlertService
{
    private readonly IAgentDailyUsageRepository _usage;
    private readonly IUserRepository<User> _users;
    private readonly IEmailNotificationService _emails;
    private readonly ILogger<ChatAlertService> _logger;

    public ChatAlertService(
        IAgentDailyUsageRepository usage,
        IUserRepository<User> users,
        IEmailNotificationService emails,
        ILogger<ChatAlertService> logger)
    {
        _usage = usage;
        _users = users;
        _emails = emails;
        _logger = logger;
    }

    public Task NotifyLowBalanceAsync(Agent agent, long availableTokens) =>
        NotifyAsync(agent, DailyNotice.LowBalance, owner => _emails.EnqueueTokenBalanceLow(owner, agent, availableTokens));

    public Task NotifyExhaustedAsync(Agent agent) =>
        NotifyAsync(agent, DailyNotice.Exhausted, owner => _emails.EnqueueTokenBalanceExhausted(owner, agent));

    public Task NotifyDailyCapAsync(Agent agent, long capTokens, DateTime resetAtUtc) =>
        NotifyAsync(agent, DailyNotice.DailyCap, owner => _emails.EnqueueDailyCapReached(owner, agent, capTokens, resetAtUtc));

    private async Task NotifyAsync(Agent agent, DailyNotice notice, Action<User> enqueue)
    {
        try
        {
            if (agent.OwnerUserId is not { } ownerId)
                return;
            if (!await _usage.TryMarkNotifiedAsync(agent.AgentId, BrasiliaDay.For(DateTime.UtcNow), notice))
                return;
            var owner = await _users.GetByIdAsync(ownerId);
            if (owner != null)
                enqueue(owner);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Aviso ao dono nao enviado (agentId={AgentId}, aviso={Notice}): {Error}",
                agent.AgentId, notice, ex.GetType().Name);
        }
    }
}
