using Microsoft.Extensions.Logging;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services;

/// <summary>
/// Convites por link para virar membro de um agente (feature 023). Nada e enviado por email: o
/// membro copia o link. O token nunca e logado; no banco ficam o hash e uma copia cifrada.
/// </summary>
public class AgentInviteService
{
    public const string InvalidInviteMessage = "Convite inválido ou expirado";
    public const string AlreadyMemberMessage = "Esta pessoa já tem acesso ao agente";
    public const string InviteNotFoundMessage = "Convite não encontrado";
    public const string AgentNotFoundMessage = "Agente nao encontrado";

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentMemberRepository<AgentMember> _members;
    private readonly IAgentInviteRepository<AgentInvite> _invites;
    private readonly IUserRepository<User> _users;
    private readonly ISecretProtector _secretProtector;
    private readonly ILogger<AgentInviteService> _logger;

    public AgentInviteService(
        IAgentRepository<Agent> agents,
        IAgentMemberRepository<AgentMember> members,
        IAgentInviteRepository<AgentInvite> invites,
        IUserRepository<User> users,
        ISecretProtector secretProtector,
        ILogger<AgentInviteService> logger)
    {
        _agents = agents;
        _members = members;
        _invites = invites;
        _users = users;
        _secretProtector = secretProtector;
        _logger = logger;
    }

    /// <summary>
    /// Cria o convite ou, se ja houver um pendente no prazo para o mesmo email, renova a validade e
    /// devolve o mesmo link. Created = false quando renovou.
    /// </summary>
    public async Task<(AgentInvite Invite, string Token, bool Created)> CreateAsync(long agentId, long userId, string email)
    {
        await RequireMemberAsync(agentId, userId);
        var normalized = User.NormalizeEmail(email);
        var now = DateTime.UtcNow;

        var invitedUser = await _users.GetByEmailAsync(normalized);
        if (invitedUser != null && await _members.IsMemberAsync(agentId, invitedUser.UserId))
            throw new InvalidOperationException(AlreadyMemberMessage);

        var pending = await _invites.GetPendingAsync(agentId, normalized);
        if (pending != null)
        {
            if (pending.IsPendingAt(now) && !string.IsNullOrEmpty(pending.TokenEncrypted))
            {
                pending.ExpiresAt = now.AddDays(AgentInvite.ValidityDays);
                await _invites.UpdateAsync(pending);
                _logger.LogInformation("Convite renovado: agentInviteId={InviteId} agentId={AgentId} userId={UserId}",
                    pending.AgentInviteId, agentId, userId);
                return (pending, _secretProtector.Unprotect(pending.TokenEncrypted), false);
            }

            // Pendente vencido: sai do caminho do indice unico de pendentes antes de criar outro.
            Close(pending, AgentInviteStatus.Cancelled);
            await _invites.UpdateAsync(pending);
        }

        var token = AgentInvite.GenerateToken();
        var invite = new AgentInvite
        {
            AgentId = agentId,
            Email = normalized,
            InvitedByUserId = userId,
            TokenHash = AgentInvite.ComputeHash(token),
            TokenEncrypted = _secretProtector.Protect(token),
            Status = AgentInviteStatus.Pending,
            ExpiresAt = now.AddDays(AgentInvite.ValidityDays)
        };
        var created = await _invites.AddAsync(invite);
        _logger.LogInformation("Convite criado: agentInviteId={InviteId} agentId={AgentId} userId={UserId}",
            created.AgentInviteId, agentId, userId);
        return (created, token, true);
    }

    /// <summary>Convites pendentes e no prazo, com o token decifrado para o membro copiar o link.</summary>
    public async Task<List<(AgentInvite Invite, string Token)>> ListPendingAsync(long agentId, long userId)
    {
        await RequireMemberAsync(agentId, userId);
        var invites = await _invites.ListPendingByAgentAsync(agentId, DateTime.UtcNow);
        return invites
            .Where(i => !string.IsNullOrEmpty(i.TokenEncrypted))
            .Select(i => (i, _secretProtector.Unprotect(i.TokenEncrypted!)))
            .ToList();
    }

    public async Task CancelAsync(long agentId, long inviteId, long userId)
    {
        await RequireMemberAsync(agentId, userId);
        var invite = await _invites.GetByIdAsync(agentId, inviteId);
        if (invite == null || !invite.IsPendingAt(DateTime.UtcNow))
            throw new KeyNotFoundException(InviteNotFoundMessage);

        Close(invite, AgentInviteStatus.Cancelled);
        await _invites.UpdateAsync(invite);
        _logger.LogInformation("Convite cancelado: agentInviteId={InviteId} agentId={AgentId} userId={UserId}",
            inviteId, agentId, userId);
    }

    /// <summary>Convite valido pelo token (com agente e quem convidou). Qualquer falha: a mesma mensagem.</summary>
    public async Task<AgentInvite> GetPreviewAsync(string token)
    {
        if (!AgentInvite.HasExpectedFormat(token))
            throw new KeyNotFoundException(InvalidInviteMessage);

        var invite = await _invites.GetByTokenHashAsync(AgentInvite.ComputeHash(token));
        if (invite == null || !invite.IsPendingAt(DateTime.UtcNow))
            throw new KeyNotFoundException(InvalidInviteMessage);

        return invite;
    }

    /// <summary>Aceita o convite com a conta logada, que precisa ter o email convidado. Devolve o agente.</summary>
    public async Task<Agent> AcceptAsync(string token, long userId)
    {
        var invite = await GetPreviewAsync(token);

        var user = await _users.GetByIdAsync(userId);
        if (user == null || !user.IsActive)
            throw new KeyNotFoundException(InvalidInviteMessage);
        if (User.NormalizeEmail(user.Email) != invite.Email)
            throw new AgentInviteEmailMismatchException();

        if (!await _members.IsMemberAsync(invite.AgentId, userId))
        {
            await _members.AddAsync(new AgentMember
            {
                AgentId = invite.AgentId,
                UserId = userId,
                InvitedByUserId = invite.InvitedByUserId
            });
        }

        Close(invite, AgentInviteStatus.Accepted);
        invite.AcceptedByUserId = userId;
        invite.AcceptedAt = DateTime.UtcNow;
        await _invites.UpdateAsync(invite);
        _logger.LogInformation("Convite aceito: agentInviteId={InviteId} agentId={AgentId} userId={UserId}",
            invite.AgentInviteId, invite.AgentId, userId);

        return await _agents.GetByIdAsync(invite.AgentId, userId)
            ?? throw new KeyNotFoundException(AgentNotFoundMessage);
    }

    private async Task RequireMemberAsync(long agentId, long userId)
    {
        if (await _agents.GetByIdAsync(agentId, userId) == null)
            throw new KeyNotFoundException(AgentNotFoundMessage);
    }

    private static void Close(AgentInvite invite, AgentInviteStatus status)
    {
        invite.Status = status;
        invite.TokenEncrypted = null;
    }
}
