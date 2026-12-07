using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services;

/// <summary>
/// Membros de um agente (feature 023). Todo membro ve a lista; so o dono remove membros; os
/// demais podem sair. O dono nunca sai nem e removido.
/// </summary>
public class AgentMemberService
{
    public const string OwnerCannotBeRemovedMessage = "O dono não pode ser removido";
    public const string OwnerCannotLeaveMessage = "O dono não pode sair do agente";
    public const string MemberNotFoundMessage = "Membro não encontrado";

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentMemberRepository<AgentMember> _members;
    private readonly IEmailNotificationService _emails;
    private readonly ILogger<AgentMemberService> _logger;

    public AgentMemberService(
        IAgentRepository<Agent> agents,
        IAgentMemberRepository<AgentMember> members,
        IEmailNotificationService emails,
        ILogger<AgentMemberService> logger)
    {
        _agents = agents;
        _members = members;
        _emails = emails;
        _logger = logger;
    }

    public async Task<(Agent Agent, List<AgentMember> Members)> ListAsync(long agentId, long userId)
    {
        var agent = await RequireAgentAsync(agentId, userId);
        return (agent, await _members.ListByAgentAsync(agentId));
    }

    public async Task RemoveAsync(long agentId, long memberUserId, long userId)
    {
        var agent = await RequireAgentAsync(agentId, userId);
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.RemoveMemberMessage);
        if (memberUserId == agent.OwnerUserId)
            throw new InvalidOperationException(OwnerCannotBeRemovedMessage);

        if (!await _members.RemoveAsync(agentId, memberUserId))
            throw new KeyNotFoundException(MemberNotFoundMessage);
        _logger.LogInformation("Membro removido: agentId={AgentId} memberUserId={MemberUserId} userId={UserId}",
            agentId, memberUserId, userId);
        await _emails.NotifyMemberRemovedAsync(agent, memberUserId, userId);
    }

    public async Task LeaveAsync(long agentId, long userId)
    {
        var agent = await RequireAgentAsync(agentId, userId);
        if (agent.OwnerUserId == userId)
            throw new InvalidOperationException(OwnerCannotLeaveMessage);

        if (!await _members.RemoveAsync(agentId, userId))
            return;
        _logger.LogInformation("Membro saiu do agente: agentId={AgentId} userId={UserId}", agentId, userId);
        await _emails.NotifyMemberLeftAsync(agent, userId);
    }

    private async Task<Agent> RequireAgentAsync(long agentId, long userId)
    {
        return await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException(AgentInviteService.AgentNotFoundMessage);
    }
}
