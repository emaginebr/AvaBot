namespace AvaBot.Application.Services.Email;

/// <summary>
/// Tipos de email da feature 025. Cada valor corresponde a uma pasta em EmailTemplates/ com
/// subject.txt, body.html e body.txt.
/// </summary>
public enum EmailTemplate
{
    Welcome,
    PasswordReset,
    PasswordChanged,
    AgentInvite,
    InviteAccepted,
    AgentSuspended,
    AgentReactivated,
    MemberRemoved,
    MemberLeft,
    PlanChanged,
    TokensPurchased,
    PaymentPending,
    PaymentOverdue,
    PlanExpired,
    SubscriptionRequired,
    EmailVerification,
    TokenBalanceLow,
    TokenBalanceExhausted,
    DailyCapReached
}

public static class EmailTemplateCatalog
{
    /// <summary>Campos que entram em todo email, preenchidos pelo renderizador.</summary>
    public static readonly IReadOnlyList<string> CommonFields = new[] { "appName", "appUrl", "year" };

    private static readonly IReadOnlyDictionary<EmailTemplate, (string Folder, string[] Fields)> Entries =
        new Dictionary<EmailTemplate, (string, string[])>
        {
            [EmailTemplate.Welcome] = ("welcome", new[] { "userName", "panelUrl" }),
            [EmailTemplate.PasswordReset] = ("password-reset", new[] { "userName", "resetUrl", "validityMinutes" }),
            [EmailTemplate.PasswordChanged] = ("password-changed", new[] { "userName", "changedAt", "forgotUrl" }),
            [EmailTemplate.AgentInvite] = ("agent-invite", new[] { "agentName", "inviterName", "acceptUrl", "expiresAt" }),
            [EmailTemplate.InviteAccepted] = ("invite-accepted", new[] { "inviterName", "memberName", "memberEmail", "agentName", "membersUrl" }),
            [EmailTemplate.AgentSuspended] = ("agent-suspended", new[] { "userName", "agentName", "actorName", "changedAt", "settingsUrl" }),
            [EmailTemplate.AgentReactivated] = ("agent-reactivated", new[] { "userName", "agentName", "actorName", "changedAt", "settingsUrl" }),
            [EmailTemplate.MemberRemoved] = ("member-removed", new[] { "userName", "agentName", "actorName" }),
            [EmailTemplate.MemberLeft] = ("member-left", new[] { "ownerName", "memberName", "memberEmail", "agentName", "membersUrl" }),
            // Feature 031: troca de plano e compra de tokens. Feature 032: paymentNote (cobranca ou nao).
            [EmailTemplate.PlanChanged] = ("plan-changed", new[] { "userName", "agentName", "changeLabel", "fromPlan", "toPlan", "cycleLabel", "amountLabel", "featuresSummary", "actorName", "changedAt", "paymentNote", "periodNote", "planUrl", "purchasesUrl" }),
            [EmailTemplate.TokensPurchased] = ("tokens-purchased", new[] { "userName", "agentName", "tokensLabel", "balanceLabel", "validUntil", "actorName", "purchasedAt", "paymentNote", "planUrl", "purchasesUrl" }),
            // Feature 032: assinaturas (research R12). O link e sempre o do painel, nunca a pagina do Asaas.
            [EmailTemplate.PaymentPending] = ("payment-pending", new[] { "userName", "agentName", "planName", "amountLabel", "methodLabel", "dueDate", "expiresOn", "planUrl" }),
            [EmailTemplate.PaymentOverdue] = ("payment-overdue", new[] { "userName", "agentName", "planName", "amountLabel", "expiresOn", "planUrl" }),
            [EmailTemplate.PlanExpired] = ("plan-expired", new[] { "userName", "agentName", "fromPlan", "reasonLabel", "planUrl" }),
            [EmailTemplate.SubscriptionRequired] = ("subscription-required", new[] { "userName", "agentName", "planName", "renewsAt", "planUrl" }),
            // Feature 036: codigo de confirmacao do e-mail (research R4). O codigo nunca vai para o log.
            [EmailTemplate.EmailVerification] = ("email-verification", new[] { "userName", "code", "validityMinutes" }),
            // Feature 040: avisos ao dono, no maximo um de cada por dia.
            [EmailTemplate.TokenBalanceLow] = ("token-balance-low", new[] { "userName", "agentName", "availableLabel", "tokensUrl", "planUrl" }),
            [EmailTemplate.TokenBalanceExhausted] = ("token-balance-exhausted", new[] { "userName", "agentName", "tokensUrl", "planUrl" }),
            [EmailTemplate.DailyCapReached] = ("daily-cap-reached", new[] { "userName", "agentName", "capLabel", "resetAt", "tokensUrl" })
        };

    public static string Folder(this EmailTemplate template) => Entries[template].Folder;

    /// <summary>Campos que o chamador precisa informar (alem dos comuns).</summary>
    public static IReadOnlyList<string> RequiredFields(this EmailTemplate template) => Entries[template].Fields;
}
