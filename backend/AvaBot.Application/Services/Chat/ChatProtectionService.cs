using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040 (US4/US6): teto diario do canal publico e bloqueios no painel. Membros veem; so o dono altera o teto.
/// Quem nao e membro recebe "nao encontrado".
/// </summary>
public class ChatProtectionService
{
    public const int MinCapPercent = 1;
    public const int MaxCapPercent = 100;

    private readonly IAgentRepository<Agent> _agents;
    private readonly DailyCapService _dailyCap;
    private readonly ChatBlockService _blocks;

    public ChatProtectionService(IAgentRepository<Agent> agents, DailyCapService dailyCap, ChatBlockService blocks)
    {
        _agents = agents;
        _dailyCap = dailyCap;
        _blocks = blocks;
    }

    public async Task<ChatProtectionInfo> GetAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        return await _dailyCap.GetInfoAsync(agent, agent.OwnerUserId == userId);
    }

    /// <summary>Altera o teto (1 a 100) ou volta ao padrao (nulo). Vale na proxima pergunta. Nao ha como desligar.</summary>
    public async Task<ChatProtectionInfo> UpdateAsync(long agentId, ChatProtectionUpdateInfo info, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        if (info.DailyCapPercent is { } percent && (percent < MinCapPercent || percent > MaxCapPercent))
            throw new ArgumentException($"O teto diário deve ficar entre {MinCapPercent}% e {MaxCapPercent}%.");

        agent.DailyPublicCapPercent = (short?)info.DailyCapPercent;
        agent.UpdatedAt = DateTime.UtcNow;
        var updated = await _agents.UpdateAsync(agent);
        return await _dailyCap.GetInfoAsync(updated, canEdit: true);
    }

    public async Task<ChatBlocksSummaryInfo> GetBlocksAsync(long agentId, long userId, int days)
    {
        var agent = await LoadAsync(agentId, userId);
        return await _blocks.GetSummaryAsync(agent.AgentId, days);
    }

    private async Task<Agent> LoadAsync(long agentId, long userId) =>
        await _agents.GetByIdAsync(agentId, userId) ?? throw new KeyNotFoundException("Agente nao encontrado");
}
