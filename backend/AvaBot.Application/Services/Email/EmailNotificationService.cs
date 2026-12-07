using System.Globalization;
using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Email;

/// <summary>
/// Os emails do AvaBot (feature 025), um metodo por tipo. Os avisos vao para a fila; so o convite
/// e enviado na hora, porque o painel mostra o resultado. Nenhum metodo lanca: um email nunca
/// derruba a acao principal (FR-016).
/// </summary>
public interface IEmailNotificationService
{
    void EnqueueWelcome(User user);
    void EnqueuePasswordReset(User user, string token, int validityMinutes);
    void EnqueuePasswordChanged(User user, DateTime changedAtUtc);
    Task<EmailSendOutcome> SendAgentInviteAsync(string toEmail, string agentName, string inviterName, string token,
        DateTime expiresAtUtc, CancellationToken cancellationToken = default);
    void EnqueueInviteAccepted(User inviter, User member, string agentName);
    /// <summary>Avisa cada membro do agente (inclusive o dono) da suspensao ou reativacao.</summary>
    Task NotifyAgentStatusChangedAsync(Agent agent, long actorUserId, bool active, DateTime changedAtUtc);
    /// <summary>Avisa o membro removido. Chamar depois da remocao.</summary>
    Task NotifyMemberRemovedAsync(Agent agent, long removedUserId, long actorUserId);
    /// <summary>Avisa o dono que um membro saiu. Chamar depois da saida.</summary>
    Task NotifyMemberLeftAsync(Agent agent, long memberUserId);
}

public class EmailNotificationService : IEmailNotificationService
{
    private readonly EmailQueue _queue;
    private readonly EmailDispatcher _dispatcher;
    private readonly EmailLinkBuilder _links;
    private readonly IUserRepository<User> _users;
    private readonly IAgentMemberRepository<AgentMember> _members;
    private readonly ILogger<EmailNotificationService> _logger;

    public EmailNotificationService(
        EmailQueue queue,
        EmailDispatcher dispatcher,
        EmailLinkBuilder links,
        IUserRepository<User> users,
        IAgentMemberRepository<AgentMember> members,
        ILogger<EmailNotificationService> logger)
    {
        _queue = queue;
        _dispatcher = dispatcher;
        _links = links;
        _users = users;
        _members = members;
        _logger = logger;
    }

    public void EnqueueWelcome(User user) => Enqueue(EmailTemplate.Welcome, user, new()
    {
        ["userName"] = user.Name,
        ["panelUrl"] = _links.Panel()
    });

    public void EnqueuePasswordReset(User user, string token, int validityMinutes) => Enqueue(EmailTemplate.PasswordReset, user, new()
    {
        ["userName"] = user.Name,
        ["resetUrl"] = _links.PasswordReset(token),
        ["validityMinutes"] = validityMinutes.ToString(CultureInfo.InvariantCulture)
    });

    public void EnqueuePasswordChanged(User user, DateTime changedAtUtc) => Enqueue(EmailTemplate.PasswordChanged, user, new()
    {
        ["userName"] = user.Name,
        ["changedAt"] = EmailFormatting.FormatDateTime(changedAtUtc),
        ["forgotUrl"] = _links.ForgotPassword()
    });

    public async Task<EmailSendOutcome> SendAgentInviteAsync(string toEmail, string agentName, string inviterName,
        string token, DateTime expiresAtUtc, CancellationToken cancellationToken = default)
    {
        try
        {
            var message = new EmailMessage(EmailTemplate.AgentInvite, toEmail, null, new Dictionary<string, string>
            {
                ["agentName"] = agentName,
                ["inviterName"] = inviterName,
                ["acceptUrl"] = _links.Invite(token),
                ["expiresAt"] = EmailFormatting.FormatDateTime(expiresAtUtc)
            });
            return await _dispatcher.SendAsync(message, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro inesperado no envio do convite ({Recipient}): {Error}",
                EmailFormatting.MaskEmail(toEmail), ex.GetType().Name);
            return EmailSendOutcome.Failed;
        }
    }

    public void EnqueueInviteAccepted(User inviter, User member, string agentName) => Enqueue(EmailTemplate.InviteAccepted, inviter, new()
    {
        ["inviterName"] = inviter.Name,
        ["memberName"] = member.Name,
        ["memberEmail"] = member.Email,
        ["agentName"] = agentName,
        ["membersUrl"] = _links.Members()
    });

    public async Task NotifyAgentStatusChangedAsync(Agent agent, long actorUserId, bool active, DateTime changedAtUtc)
    {
        var template = active ? EmailTemplate.AgentReactivated : EmailTemplate.AgentSuspended;
        try
        {
            var actor = await _users.GetByIdAsync(actorUserId);
            var members = await _members.ListByAgentAsync(agent.AgentId);
            var changedAt = EmailFormatting.FormatDateTime(changedAtUtc);

            // Um email por membro (FR-017): ninguem ve o endereco dos outros.
            foreach (var recipient in members.Select(m => m.User).OfType<User>().DistinctBy(u => u.UserId))
            {
                Enqueue(template, recipient, new()
                {
                    ["userName"] = recipient.Name,
                    ["agentName"] = agent.Name,
                    ["actorName"] = actor?.Name ?? "O dono do agente",
                    ["changedAt"] = changedAt,
                    ["settingsUrl"] = _links.Settings()
                });
            }
        }
        catch (Exception ex)
        {
            LogNotifyError(template, agent.AgentId, ex);
        }
    }

    public async Task NotifyMemberRemovedAsync(Agent agent, long removedUserId, long actorUserId)
    {
        try
        {
            var removed = await _users.GetByIdAsync(removedUserId);
            if (removed == null)
                return;
            var actor = await _users.GetByIdAsync(actorUserId);
            Enqueue(EmailTemplate.MemberRemoved, removed, new()
            {
                ["userName"] = removed.Name,
                ["agentName"] = agent.Name,
                ["actorName"] = actor?.Name ?? "O dono do agente"
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.MemberRemoved, agent.AgentId, ex);
        }
    }

    public async Task NotifyMemberLeftAsync(Agent agent, long memberUserId)
    {
        try
        {
            if (agent.OwnerUserId is not { } ownerId)
                return;
            var owner = await _users.GetByIdAsync(ownerId);
            var member = await _users.GetByIdAsync(memberUserId);
            if (owner == null || member == null)
                return;
            Enqueue(EmailTemplate.MemberLeft, owner, new()
            {
                ["ownerName"] = owner.Name,
                ["memberName"] = member.Name,
                ["memberEmail"] = member.Email,
                ["agentName"] = agent.Name,
                ["membersUrl"] = _links.Members()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.MemberLeft, agent.AgentId, ex);
        }
    }

    private void LogNotifyError(EmailTemplate template, long agentId, Exception ex) =>
        _logger.LogError("Erro ao preparar o email ({Template}, agentId={AgentId}): {Error}",
            template, agentId, ex.GetType().Name);

    // Conta inativa ou sem email nao recebe nada. Nunca lanca.
    private void Enqueue(EmailTemplate template, User recipient, Dictionary<string, string> fields)
    {
        try
        {
            if (!recipient.IsActive || string.IsNullOrWhiteSpace(recipient.Email))
                return;

            _queue.TryEnqueue(new EmailMessage(template, recipient.Email, recipient.Name, fields, recipient.UserId));
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao enfileirar email ({Template}, userId={UserId}): {Error}",
                template, recipient.UserId, ex.GetType().Name);
        }
    }
}
