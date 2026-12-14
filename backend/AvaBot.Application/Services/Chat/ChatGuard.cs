using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040 (research R3): verificacao unica de toda pergunta, antes de grava-la e de chamar a IA, para o site, o
/// widget, o Telegram, o WhatsApp e o painel. Ordem: tamanho, total da conversa, ritmo, teto diario e saldo. A recusa
/// conta o bloqueio e lanca ChatRefusedException (o saldo esgotado continua com TokenQuotaExceededException).
/// </summary>
public class ChatGuard
{
    /// <summary>Intervalo minimo entre duas conferencias de saldo baixo do mesmo agente.</summary>
    private static readonly TimeSpan LowBalanceCheckInterval = TimeSpan.FromMinutes(5);

    private readonly ChatRateLimiter _rate;
    private readonly IChatMessageRepository<ChatMessage> _messages;
    private readonly DailyCapService _dailyCap;
    private readonly ITokenQuotaService _quota;
    private readonly ChatBlockService _blocks;
    private readonly ChatAlertService _alerts;
    private readonly IMemoryCache _cache;
    private readonly ChatLimitsSettings _limits;
    private readonly AgentChatLimits _agentLimits;

    public ChatGuard(
        ChatRateLimiter rate,
        IChatMessageRepository<ChatMessage> messages,
        DailyCapService dailyCap,
        ITokenQuotaService quota,
        ChatBlockService blocks,
        ChatAlertService alerts,
        IMemoryCache cache,
        IOptions<ChatLimitsSettings> limits,
        AgentChatLimits agentLimits)
    {
        _agentLimits = agentLimits;
        _rate = rate;
        _messages = messages;
        _dailyCap = dailyCap;
        _quota = quota;
        _blocks = blocks;
        _alerts = alerts;
        _cache = cache;
        _limits = limits.Value;
    }

    /// <param name="contactKey">Chat do Telegram ou numero do WhatsApp (limite por contato).</param>
    public async Task CheckAsync(Agent agent, long sessionId, AiUsageChannel channel, string content, string? contactKey = null)
    {
        if (_limits.MaxQuestionChars > 0 && content.Length > _limits.MaxQuestionChars)
            await RefuseAsync(agent, channel, ChatRefusalReason.Size);

        if (AiUsageChannelNames.IsPublic(channel))
        {
            var site = channel is AiUsageChannel.Web or AiUsageChannel.Widget;

            // Feature 041: limites do proprio agente (ou o padrao).
            var perSession = _agentLimits.ValueFor(agent, AgentChatLimits.QuestionsPerSession);
            if (site && perSession > 0
                && await _messages.CountUserMessagesAsync(sessionId) >= perSession)
                await RefuseAsync(agent, channel, ChatRefusalReason.SessionTotal);

            if (site ? !_rate.TryQuestion(agent.AgentId, sessionId, _agentLimits.ValueFor(agent, AgentChatLimits.QuestionsPerMinute))
                     : !_rate.TryContactMessage(channel, agent.AgentId, contactKey ?? sessionId.ToString(),
                         _agentLimits.ValueFor(agent, AgentChatLimits.MessagesPerMinutePerContact)))
            {
                // No Telegram e no WhatsApp o aviso sai uma vez por minuto; o resto e ignorado em silencio.
                var notify = site || _rate.TryClaimNotice($"{AiUsageChannelNames.ToKey(channel)}:{agent.AgentId}:{contactKey ?? sessionId.ToString()}");
                await RefuseAsync(agent, channel, ChatRefusalReason.Rate, notify);
            }

            var (reached, capTokens) = await _dailyCap.CheckAsync(agent);
            if (reached)
            {
                await _alerts.NotifyDailyCapAsync(agent, capTokens, _dailyCap.ResetAtUtc);
                await RefuseAsync(agent, channel, ChatRefusalReason.DailyCap);
            }
        }

        if (agent.AiMode == AiMode.AvaBot)
            await CheckBalanceAsync(agent, channel);
    }

    private async Task CheckBalanceAsync(Agent agent, AiUsageChannel channel)
    {
        try
        {
            await _quota.EnsureAvailableAsync(agent.AgentId);
        }
        catch (TokenQuotaExceededException)
        {
            await _blocks.RecordAsync(agent.AgentId, channel, ChatRefusalReason.Balance);
            await _alerts.NotifyExhaustedAsync(agent);
            throw;
        }

        // Saldo baixo: conferido no maximo a cada 5 minutos por agente (SC-006), e-mail no maximo um por dia.
        var key = $"chat-low-balance-check:{agent.AgentId}";
        if (_cache.TryGetValue(key, out _))
            return;
        _cache.Set(key, true, LowBalanceCheckInterval);

        var status = await _quota.GetStatusAsync(agent.AgentId, appliesToAgent: true);
        if (status?.Status == "low")
            await _alerts.NotifyLowBalanceAsync(agent, status.AvailableTokens);
    }

    private async Task RefuseAsync(Agent agent, AiUsageChannel channel, ChatRefusalReason reason, bool notify = true)
    {
        await _blocks.RecordAsync(agent.AgentId, channel, reason);
        throw new ChatRefusedException(reason, ChatRefusedException.MessageFor(reason, _limits.MaxQuestionChars), notify);
    }
}
