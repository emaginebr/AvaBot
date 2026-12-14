using System.Globalization;
using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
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
    /// <summary>
    /// Feature 036: codigo de confirmacao do e-mail. Devolve false quando nao conseguiu enfileirar (fila cheia ou
    /// conta inativa), para o chamador responder erro e deixar o reenvio disponivel. Nunca lanca.
    /// </summary>
    bool EnqueueEmailVerification(User user, string code, int validityMinutes);
    Task<EmailSendOutcome> SendAgentInviteAsync(string toEmail, string agentName, string inviterName, string token,
        DateTime expiresAtUtc, CancellationToken cancellationToken = default);
    void EnqueueInviteAccepted(User inviter, User member, string agentName);
    /// <summary>Avisa cada membro do agente (inclusive o dono) da suspensao ou reativacao.</summary>
    Task NotifyAgentStatusChangedAsync(Agent agent, long actorUserId, bool active, DateTime changedAtUtc);
    /// <summary>Avisa o membro removido. Chamar depois da remocao.</summary>
    Task NotifyMemberRemovedAsync(Agent agent, long removedUserId, long actorUserId);
    /// <summary>Avisa o dono que um membro saiu. Chamar depois da saida.</summary>
    Task NotifyMemberLeftAsync(Agent agent, long memberUserId);
    /// <summary>
    /// Feature 031: avisa o dono da troca de plano (upgrade, downgrade ou ciclo). Chamar depois de gravar
    /// a troca e a compra. Nunca lanca.
    /// </summary>
    void EnqueuePlanChanged(User owner, Agent agent, AgentPurchase purchase, PlanDefinition from, PlanDefinition to,
        IReadOnlyList<PlanFeature> gained, IReadOnlyList<PlanFeature> lost, string actorName);
    /// <summary>Feature 031: avisa o dono da compra de tokens avulsos. Chamar depois de gravar. Nunca lanca.</summary>
    void EnqueueTokensPurchased(User owner, Agent agent, long tokens, long extraBalance, string actorName, DateTime purchasedAtUtc);
    /// <summary>
    /// Feature 032: troca de plano com a frase do pagamento (PaymentNotes). A sobrecarga sem paymentNote usa
    /// PaymentNotes.NoCharge. Nunca lanca.
    /// </summary>
    void EnqueuePlanChanged(User owner, Agent agent, AgentPurchase purchase, PlanDefinition from, PlanDefinition to,
        IReadOnlyList<PlanFeature> gained, IReadOnlyList<PlanFeature> lost, string actorName, string paymentNote);
    /// <summary>
    /// Feature 032: compra de tokens paga, com a frase do pagamento. Chamar so na confirmacao, depois do commit.
    /// Nunca lanca.
    /// </summary>
    void EnqueueTokensPurchased(User owner, Agent agent, long tokens, long extraBalance, string actorName, DateTime purchasedAtUtc,
        string paymentNote);
    /// <summary>
    /// Feature 033: compra de tokens paga, com o saldo valido depois da compra e a validade do lote ("validos ate").
    /// Nunca lanca.
    /// </summary>
    void EnqueueTokensPurchased(User owner, Agent agent, long tokens, long availableBalance, string actorName, DateTime purchasedAtUtc,
        string paymentNote, DateTime? validUntilUtc);
    /// <summary>Feature 032: cobranca de renovacao gerada (PIX ou boleto), com link para o painel. Nunca lanca.</summary>
    void EnqueuePaymentPending(User owner, Agent agent, AgentPurchase purchase);
    /// <summary>
    /// Feature 033 (research R10): agente congelado (plano vencido em expiresOn sem pagamento), no congelamento e no
    /// lembrete. Nunca lanca.
    /// </summary>
    void EnqueuePaymentOverdue(User owner, Agent agent, string planName, decimal amount, BillingCycle cycle, DateOnly expiresOn);
    /// <summary>Feature 032: o agente voltou ao Gratuito (atraso, fim da assinatura cancelada ou sem assinatura). Nunca lanca.</summary>
    void EnqueuePlanExpired(User owner, Agent agent, string fromPlanName, PlanExpiredReason reason);
    /// <summary>Feature 032: agente em plano pago sem assinatura, perto do fim do periodo (research R9). Nunca lanca.</summary>
    void EnqueueSubscriptionRequired(User owner, Agent agent, string planName, DateTime renewsAtUtc);
    /// <summary>Feature 040: saldo de tokens abaixo de 10% da cota do plano. Nunca lanca.</summary>
    void EnqueueTokenBalanceLow(User owner, Agent agent, long availableTokens);
    /// <summary>Feature 040: pergunta bloqueada por falta de saldo. Nunca lanca.</summary>
    void EnqueueTokenBalanceExhausted(User owner, Agent agent);
    /// <summary>Feature 040: teto diario do canal publico atingido. Nunca lanca.</summary>
    void EnqueueDailyCapReached(User owner, Agent agent, long capTokens, DateTime resetAtUtc);
}

/// <summary>
/// Motivo da volta ao Gratuito (email plan-expired). Feature 033: o atraso nao leva mais ao Gratuito (a conta fica
/// congelada); Overdue fica so para compatibilidade.
/// </summary>
public enum PlanExpiredReason
{
    Overdue,
    SubscriptionCanceled,
    NoSubscription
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

    public bool EnqueueEmailVerification(User user, string code, int validityMinutes)
    {
        try
        {
            if (!user.IsActive || string.IsNullOrWhiteSpace(user.Email))
                return false;

            return _queue.TryEnqueue(new EmailMessage(EmailTemplate.EmailVerification, user.Email, user.Name, new Dictionary<string, string>
            {
                ["userName"] = user.Name,
                ["code"] = code,
                ["validityMinutes"] = validityMinutes.ToString(CultureInfo.InvariantCulture)
            }, user.UserId));
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao enfileirar email ({Template}, userId={UserId}): {Error}",
                EmailTemplate.EmailVerification, user.UserId, ex.GetType().Name);
            return false;
        }
    }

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

    public const string FeaturesUnchangedSummary = "Os recursos do plano não mudam.";
    public const string LostFeaturesNote = "As configurações continuam guardadas e voltam se você mudar de plano de novo.";

    public void EnqueuePlanChanged(User owner, Agent agent, AgentPurchase purchase, PlanDefinition from, PlanDefinition to,
        IReadOnlyList<PlanFeature> gained, IReadOnlyList<PlanFeature> lost, string actorName) =>
        EnqueuePlanChanged(owner, agent, purchase, from, to, gained, lost, actorName, PaymentNotes.NoCharge);

    public void EnqueuePlanChanged(User owner, Agent agent, AgentPurchase purchase, PlanDefinition from, PlanDefinition to,
        IReadOnlyList<PlanFeature> gained, IReadOnlyList<PlanFeature> lost, string actorName, string paymentNote)
    {
        try
        {
            var cycle = purchase.BillingCycle ?? BillingCycle.Monthly;
            Enqueue(EmailTemplate.PlanChanged, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["changeLabel"] = ChangeLabel(purchase.Type),
                ["fromPlan"] = purchase.FromPlanName ?? from.Name,
                ["toPlan"] = purchase.ToPlanName ?? to.Name,
                ["cycleLabel"] = CycleLabel(to, cycle),
                ["amountLabel"] = AmountLabel(purchase.Amount, cycle),
                ["featuresSummary"] = FeaturesSummary(gained, lost),
                ["actorName"] = string.IsNullOrWhiteSpace(actorName) ? owner.Name : actorName,
                ["changedAt"] = EmailFormatting.FormatDateTime(purchase.CreatedAt),
                ["paymentNote"] = string.IsNullOrWhiteSpace(paymentNote) ? PaymentNotes.NoCharge : paymentNote,
                ["periodNote"] = PlanPeriodNote(agent, to),
                ["planUrl"] = _links.Plan(),
                ["purchasesUrl"] = _links.Purchases()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.PlanChanged, agent.AgentId, ex);
        }
    }

    public void EnqueueTokensPurchased(User owner, Agent agent, long tokens, long extraBalance, string actorName, DateTime purchasedAtUtc) =>
        EnqueueTokensPurchased(owner, agent, tokens, extraBalance, actorName, purchasedAtUtc, PaymentNotes.NoCharge);

    public void EnqueueTokensPurchased(User owner, Agent agent, long tokens, long extraBalance, string actorName, DateTime purchasedAtUtc,
        string paymentNote) =>
        EnqueueTokensPurchased(owner, agent, tokens, extraBalance, actorName, purchasedAtUtc, paymentNote, null);

    public void EnqueueTokensPurchased(User owner, Agent agent, long tokens, long availableBalance, string actorName, DateTime purchasedAtUtc,
        string paymentNote, DateTime? validUntilUtc)
    {
        try
        {
            Enqueue(EmailTemplate.TokensPurchased, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["tokensLabel"] = $"{EmailFormatting.FormatNumber(tokens)} tokens",
                ["balanceLabel"] = $"{EmailFormatting.FormatNumber(Math.Max(0, availableBalance))} tokens",
                ["validUntil"] = validUntilUtc is { } until ? EmailFormatting.FormatDateTime(until) : "—",
                ["actorName"] = string.IsNullOrWhiteSpace(actorName) ? owner.Name : actorName,
                ["purchasedAt"] = EmailFormatting.FormatDateTime(purchasedAtUtc),
                ["paymentNote"] = string.IsNullOrWhiteSpace(paymentNote) ? PaymentNotes.NoCharge : paymentNote,
                ["planUrl"] = _links.Plan(),
                ["purchasesUrl"] = _links.Purchases()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.TokensPurchased, agent.AgentId, ex);
        }
    }

    public void EnqueuePaymentPending(User owner, Agent agent, AgentPurchase purchase)
    {
        try
        {
            var cycle = purchase.BillingCycle ?? BillingCycle.Monthly;
            Enqueue(EmailTemplate.PaymentPending, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["planName"] = purchase.ToPlanName ?? purchase.ToPlanKey ?? agent.PlanKey,
                ["amountLabel"] = AmountLabel(purchase.Amount, cycle),
                ["methodLabel"] = purchase.PaymentMethod is { } method ? PaymentEnumNames.Label(method) : "—",
                ["dueDate"] = purchase.DueDate is { } due ? FormatDate(due) : "—",
                ["expiresOn"] = AgentPlanPolicy.IsPaidPlan(agent.PlanKey) ? FormatDate(PlanPeriod.ExpiresOn(agent.PlanRenewsAt)) : "—",
                ["planUrl"] = _links.Plan()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.PaymentPending, agent.AgentId, ex);
        }
    }

    public void EnqueuePaymentOverdue(User owner, Agent agent, string planName, decimal amount, BillingCycle cycle, DateOnly expiresOn)
    {
        try
        {
            Enqueue(EmailTemplate.PaymentOverdue, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["planName"] = planName,
                ["amountLabel"] = AmountLabel(amount, cycle),
                ["expiresOn"] = FormatDate(expiresOn),
                ["planUrl"] = _links.Plan()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.PaymentOverdue, agent.AgentId, ex);
        }
    }

    public void EnqueuePlanExpired(User owner, Agent agent, string fromPlanName, PlanExpiredReason reason)
    {
        try
        {
            Enqueue(EmailTemplate.PlanExpired, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["fromPlan"] = fromPlanName,
                ["reasonLabel"] = PlanExpiredReasonLabel(reason),
                ["planUrl"] = _links.Plan()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.PlanExpired, agent.AgentId, ex);
        }
    }

    public void EnqueueTokenBalanceLow(User owner, Agent agent, long availableTokens)
    {
        try
        {
            Enqueue(EmailTemplate.TokenBalanceLow, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["availableLabel"] = $"{EmailFormatting.FormatNumber(Math.Max(0, availableTokens))} tokens",
                ["tokensUrl"] = _links.Tokens(),
                ["planUrl"] = _links.Plan()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.TokenBalanceLow, agent.AgentId, ex);
        }
    }

    public void EnqueueTokenBalanceExhausted(User owner, Agent agent)
    {
        try
        {
            Enqueue(EmailTemplate.TokenBalanceExhausted, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["tokensUrl"] = _links.Tokens(),
                ["planUrl"] = _links.Plan()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.TokenBalanceExhausted, agent.AgentId, ex);
        }
    }

    public void EnqueueDailyCapReached(User owner, Agent agent, long capTokens, DateTime resetAtUtc)
    {
        try
        {
            Enqueue(EmailTemplate.DailyCapReached, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["capLabel"] = $"{EmailFormatting.FormatNumber(capTokens)} tokens",
                ["resetAt"] = EmailFormatting.FormatDateTime(resetAtUtc),
                ["tokensUrl"] = _links.Tokens()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.DailyCapReached, agent.AgentId, ex);
        }
    }

    public void EnqueueSubscriptionRequired(User owner, Agent agent, string planName, DateTime renewsAtUtc)
    {
        try
        {
            Enqueue(EmailTemplate.SubscriptionRequired, owner, new()
            {
                ["userName"] = owner.Name,
                ["agentName"] = agent.Name,
                ["planName"] = planName,
                ["renewsAt"] = FormatDate(DateOnly.FromDateTime(EmailFormatting.ToBrasilia(renewsAtUtc))),
                ["planUrl"] = _links.Plan()
            });
        }
        catch (Exception ex)
        {
            LogNotifyError(EmailTemplate.SubscriptionRequired, agent.AgentId, ex);
        }
    }

    public static string PlanExpiredReasonLabel(PlanExpiredReason reason) => reason switch
    {
        PlanExpiredReason.Overdue => "O pagamento da renovação não foi confirmado no prazo, e a assinatura foi encerrada.",
        PlanExpiredReason.SubscriptionCanceled => "A assinatura foi cancelada e o período já pago terminou.",
        _ => "O período do plano terminou sem uma assinatura ativa."
    };

    /// <summary>
    /// Feature 033 (research R10): vencimento do periodo e validade dos tokens do plano no email plan-changed. Plano
    /// sem preco (Gratuito): sem vencimento.
    /// </summary>
    public static string PlanPeriodNote(Agent agent, PlanDefinition to)
    {
        if (to.Key == PlanKeys.Free || to.MonthlyPrice <= 0 || !AgentPlanPolicy.IsPaidPlan(agent.PlanKey))
            return "O plano Gratuito não tem vencimento.";
        var expiresOn = FormatDate(PlanPeriod.ExpiresOn(agent.PlanRenewsAt));
        return to.MonthlyTokens > 0
            ? $"O plano vence em {expiresOn}. Os tokens do plano são válidos até {expiresOn}."
            : $"O plano vence em {expiresOn}.";
    }

    /// <summary>08/12/2026.</summary>
    public static string FormatDate(DateOnly date) => date.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Upgrade de plano / Downgrade de plano / Troca de ciclo.</summary>
    public static string ChangeLabel(PurchaseType type) => type switch
    {
        PurchaseType.Upgrade => "Upgrade de plano",
        PurchaseType.Downgrade => "Downgrade de plano",
        PurchaseType.CycleChange => "Troca de ciclo",
        PurchaseType.Renewal => "Renovação do plano",
        _ => "Troca de plano"
    };

    /// <summary>mensal / anual (20% de desconto); o percentual vem do plano.</summary>
    public static string CycleLabel(PlanDefinition plan, BillingCycle cycle)
    {
        if (cycle != BillingCycle.Annual)
            return "mensal";
        return plan.AnnualDiscountPercent > 0
            ? $"anual ({EmailFormatting.FormatPercent(plan.AnnualDiscountPercent)}% de desconto)"
            : "anual";
    }

    /// <summary>R$ 990,00 por mês / R$ 9.504,00 por ano / Gratuito (valor 0) / — (sem valor).</summary>
    public static string AmountLabel(decimal? amount, BillingCycle cycle)
    {
        if (amount is not { } value)
            return "—";
        if (value <= 0)
            return "Gratuito";
        return $"{EmailFormatting.FormatMoney(value)} {(cycle == BillingCycle.Annual ? "por ano" : "por mês")}";
    }

    /// <summary>Frase pronta com os recursos liberados e desligados (research R5).</summary>
    public static string FeaturesSummary(IReadOnlyList<PlanFeature> gained, IReadOnlyList<PlanFeature> lost)
    {
        var parts = new List<string>();
        if (gained.Count > 0)
            parts.Add($"Recursos liberados: {EmailFormatting.JoinList(gained.Select(f => f.DisplayName()).ToList())}.");
        if (lost.Count > 0)
            parts.Add($"Recursos desligados: {EmailFormatting.JoinList(lost.Select(f => f.DisplayName()).ToList())}. {LostFeaturesNote}");
        return parts.Count == 0 ? FeaturesUnchangedSummary : string.Join(" ", parts);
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
