using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040 (US4/US6) e 041: teto diario do canal publico, limites do atendimento e bloqueios na pagina Seguranca.
/// Membros veem; so o dono altera. Quem nao e membro recebe "nao encontrado". Toda alteracao fica registrada.
/// </summary>
public class ChatProtectionService
{
    public const int MinCapPercent = 1;
    public const int MaxCapPercent = 100;
    public const string DailyCapSetting = "daily_cap_percent";

    private readonly IAgentRepository<Agent> _agents;
    private readonly DailyCapService _dailyCap;
    private readonly ChatBlockService _blocks;
    private readonly AgentChatLimits _limits;
    private readonly IAgentSecurityChangeRepository<AgentSecurityChange> _changes;

    public ChatProtectionService(
        IAgentRepository<Agent> agents,
        DailyCapService dailyCap,
        ChatBlockService blocks,
        AgentChatLimits limits,
        IAgentSecurityChangeRepository<AgentSecurityChange> changes)
    {
        _agents = agents;
        _dailyCap = dailyCap;
        _blocks = blocks;
        _limits = limits;
        _changes = changes;
    }

    public async Task<ChatProtectionInfo> GetAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        return await InfoAsync(agent, agent.OwnerUserId == userId);
    }

    private async Task<ChatProtectionInfo> InfoAsync(Agent agent, bool canEdit)
    {
        var info = await _dailyCap.GetInfoAsync(agent, canEdit);
        info.Limits = _limits.Describe(agent);
        return info;
    }

    /// <summary>
    /// Grava o estado completo (teto e limites; nulo = padrao). Vale na proxima acao. Nao ha como desligar: fora da
    /// faixa e recusado e nada muda.
    /// </summary>
    public async Task<ChatProtectionInfo> UpdateAsync(long agentId, ChatProtectionUpdateInfo info, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        if (info.DailyCapPercent is { } percent && (percent < MinCapPercent || percent > MaxCapPercent))
            throw new ArgumentException($"O teto diário deve ficar entre {MinCapPercent}% e {MaxCapPercent}%.");

        var wanted = new Dictionary<string, int?>
        {
            [AgentChatLimits.QuestionsPerMinute] = info.QuestionsPerMinute,
            [AgentChatLimits.QuestionsPerSession] = info.QuestionsPerSession,
            [AgentChatLimits.SessionsPerHourPerOrigin] = info.SessionsPerHourPerOrigin,
            [AgentChatLimits.ConnectionsPerOrigin] = info.ConnectionsPerOrigin,
            [AgentChatLimits.MessagesPerMinutePerContact] = info.MessagesPerMinutePerContact,
        };
        foreach (var definition in AgentChatLimits.Definitions)
        {
            if (wanted[definition.Key] is { } value && (value < definition.Min || value > definition.Max))
                throw new ArgumentException(AgentChatLimits.RangeMessage(definition));
        }

        var now = DateTime.UtcNow;
        var changes = new List<AgentSecurityChange>();
        void Track(string setting, int? oldValue, int? newValue)
        {
            if (oldValue != newValue)
                changes.Add(new AgentSecurityChange
                {
                    AgentId = agent.AgentId, UserId = userId, Setting = setting, OldValue = oldValue, NewValue = newValue, CreatedAt = now
                });
        }

        Track(DailyCapSetting, agent.DailyPublicCapPercent, info.DailyCapPercent);
        agent.DailyPublicCapPercent = (short?)info.DailyCapPercent;
        foreach (var definition in AgentChatLimits.Definitions)
        {
            var value = wanted[definition.Key];
            Track(definition.Key, definition.Get(agent), value);
            definition.Set(agent, (short?)value);
        }

        if (changes.Count == 0)
            return await InfoAsync(agent, canEdit: true);

        agent.UpdatedAt = now;
        var updated = await _agents.UpdateAsync(agent);
        await _changes.AddRangeAsync(changes);
        return await InfoAsync(updated, canEdit: true);
    }

    public async Task<ChatBlocksSummaryInfo> GetBlocksAsync(long agentId, long userId, int days)
    {
        var agent = await LoadAsync(agentId, userId);
        return await _blocks.GetSummaryAsync(agent.AgentId, days);
    }

    private async Task<Agent> LoadAsync(long agentId, long userId) =>
        await _agents.GetByIdAsync(agentId, userId) ?? throw new KeyNotFoundException("Agente nao encontrado");
}
