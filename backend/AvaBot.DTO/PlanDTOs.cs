using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Feature 028: planos dos agentes (contracts/api.md). Nenhum dado de pagamento.

public class PlanInfo
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("monthlyPrice")]
    public decimal MonthlyPrice { get; set; }

    [JsonPropertyName("annualDiscountPercent")]
    public decimal AnnualDiscountPercent { get; set; }

    [JsonPropertyName("annualMonthlyPrice")]
    public decimal AnnualMonthlyPrice { get; set; }

    [JsonPropertyName("annualTotalPrice")]
    public decimal AnnualTotalPrice { get; set; }

    [JsonPropertyName("monthlyTokens")]
    public long MonthlyTokens { get; set; }

    [JsonPropertyName("customBranding")]
    public bool CustomBranding { get; set; }

    [JsonPropertyName("telegram")]
    public bool Telegram { get; set; }

    [JsonPropertyName("whatsapp")]
    public bool Whatsapp { get; set; }

    [JsonPropertyName("powerBI")]
    public bool PowerBI { get; set; }

    [JsonPropertyName("mcp")]
    public bool Mcp { get; set; }

    /// <summary>
    /// Feature 033: item informativo "Consultoria personalizada" (so no Max). Nao e um recurso do plano: nao aparece
    /// em lostFeatures nem em plan_feature_unavailable.
    /// </summary>
    [JsonPropertyName("consulting")]
    public bool Consulting { get; set; }
}

public class PlanCatalogInfo
{
    [JsonPropertyName("plans")]
    public List<PlanInfo> Plans { get; set; } = new();

    [JsonPropertyName("tokenPacks")]
    public List<long> TokenPacks { get; set; } = new();

    /// <summary>Feature 032: preco de cada pacote em US$ e R$, com a disponibilidade (research R3).</summary>
    [JsonPropertyName("tokenPackPrices")]
    public List<TokenPackPriceInfo> TokenPackPrices { get; set; } = new();

    /// <summary>Feature 032: pagamento ligado, formas aceitas e valor minimo.</summary>
    [JsonPropertyName("payments")]
    public PaymentsAvailabilityInfo Payments { get; set; } = new();
}

/// <summary>Recursos liberados pelo plano do agente (AgentInfo.features).</summary>
public class PlanFeaturesInfo
{
    [JsonPropertyName("customBranding")]
    public bool CustomBranding { get; set; }

    [JsonPropertyName("telegram")]
    public bool Telegram { get; set; }

    [JsonPropertyName("whatsapp")]
    public bool Whatsapp { get; set; }

    [JsonPropertyName("powerBI")]
    public bool PowerBI { get; set; }

    [JsonPropertyName("mcp")]
    public bool Mcp { get; set; }
}

public class AgentPlanInfo
{
    [JsonPropertyName("planKey")]
    public string PlanKey { get; set; } = string.Empty;

    [JsonPropertyName("planName")]
    public string PlanName { get; set; } = string.Empty;

    [JsonPropertyName("billingCycle")]
    public string BillingCycle { get; set; } = "monthly";

    [JsonPropertyName("startedAt")]
    public DateTime StartedAt { get; set; }

    /// <summary>Feature 033: fim da cobertura paga (plan_renews_at, UTC, 00:00 de Brasilia do dia seguinte ao vencimento).</summary>
    [JsonPropertyName("renewsAt")]
    public DateTime RenewsAt { get; set; }

    /// <summary>Feature 033: vencimento do periodo pago em vigor (data de Brasilia); nulo no Gratuito.</summary>
    [JsonPropertyName("expiresOn")]
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>Feature 033 (research R4): plano pago vencido sem pagamento; o agente nao atende.</summary>
    [JsonPropertyName("frozen")]
    public bool Frozen { get; set; }

    /// <summary>Feature 033: compra em aberto para o botao "Pagar agora" quando frozen.</summary>
    [JsonPropertyName("pendingPurchaseId")]
    public long? PendingPurchaseId { get; set; }

    /// <summary>O usuario e o dono do agente (FR-008).</summary>
    [JsonPropertyName("canChange")]
    public bool CanChange { get; set; }

    /// <summary>Falso quando o plano atual foi retirado do catalogo (FR-004).</summary>
    [JsonPropertyName("planActive")]
    public bool PlanActive { get; set; }

    /// <summary>
    /// Dados do plano atual, mesmo retirado do catalogo (GET /plans so lista os ativos).
    /// Nulo so quando a chave nao existe mais na configuracao.
    /// </summary>
    [JsonPropertyName("plan")]
    public PlanInfo? Plan { get; set; }

    [JsonPropertyName("history")]
    public List<AgentPlanHistoryInfo> History { get; set; } = new();

    /// <summary>
    /// Feature 032: troca agendada para a proxima renovacao paga (downgrade pago ou anual para mensal). Nulo sem
    /// agendamento.
    /// </summary>
    [JsonPropertyName("scheduled")]
    public AgentPlanScheduledInfo? Scheduled { get; set; }

    /// <summary>
    /// Feature 035 (research R5): renovacao com downgrade (ou anual para mensal) ja paga, aguardando o fim do periodo:
    /// quando ela passa a valer. Nulo sem renovacao aguardando.
    /// </summary>
    [JsonPropertyName("pendingApplyAt")]
    public DateTime? PendingApplyAt { get; set; }

    /// <summary>Feature 035: nome do plano da renovacao paga aguardando (com pendingApplyAt).</summary>
    [JsonPropertyName("pendingPlanName")]
    public string? PendingPlanName { get; set; }
}

/// <summary>Feature 032: troca de plano agendada; vale em effectiveAt (a renovacao).</summary>
public class AgentPlanScheduledInfo
{
    [JsonPropertyName("planKey")]
    public string PlanKey { get; set; } = string.Empty;

    [JsonPropertyName("planName")]
    public string PlanName { get; set; } = string.Empty;

    /// <summary>monthly | annual.</summary>
    [JsonPropertyName("billingCycle")]
    public string BillingCycle { get; set; } = "monthly";

    [JsonPropertyName("effectiveAt")]
    public DateTime EffectiveAt { get; set; }
}

/// <summary>
/// Feature 032: plano pago pedido sem pagamento. Dados do 402 de PUT agents/{id}/plan e campo requiresPayment da
/// resposta da criacao do agente (que nasce no Gratuito).
/// </summary>
public class RequiresPaymentInfo
{
    [JsonPropertyName("requiresPayment")]
    public bool RequiresPayment { get; set; } = true;

    [JsonPropertyName("planKey")]
    public string PlanKey { get; set; } = string.Empty;

    /// <summary>monthly | annual.</summary>
    [JsonPropertyName("billingCycle")]
    public string BillingCycle { get; set; } = "monthly";
}

public class AgentPlanHistoryInfo
{
    [JsonPropertyName("fromPlanKey")]
    public string? FromPlanKey { get; set; }

    [JsonPropertyName("toPlanKey")]
    public string ToPlanKey { get; set; } = string.Empty;

    [JsonPropertyName("billingCycle")]
    public string BillingCycle { get; set; } = "monthly";

    /// <summary>created | changed | migration.</summary>
    [JsonPropertyName("reason")]
    public string Reason { get; set; } = "changed";

    [JsonPropertyName("changedBy")]
    public string? ChangedBy { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }
}

public class AgentPlanChangeInfo
{
    [JsonPropertyName("planKey")]
    public string? PlanKey { get; set; }

    /// <summary>monthly | annual.</summary>
    [JsonPropertyName("billingCycle")]
    public string? BillingCycle { get; set; }

    /// <summary>Obrigatorio quando a troca desliga recursos em uso (FR-009).</summary>
    [JsonPropertyName("confirm")]
    public bool Confirm { get; set; }
}

/// <summary>Feature 035 (research R6): tipo da troca de plano devolvido pela previa (PlanPreviewInfo.changeKind).</summary>
public static class PlanChangeKinds
{
    /// <summary>Plano de ordem maior: cobrado agora, com o credito do periodo em vigor; vale na confirmacao.</summary>
    public const string Upgrade = "upgrade";
    /// <summary>Plano pago de ordem menor: agendado para o fim do periodo pago, sem cobranca agora.</summary>
    public const string Downgrade = "downgrade";
    /// <summary>Mensal para anual (mesmo plano ou de ordem menor): cobrado agora, com o credito.</summary>
    public const string ToAnnual = "to_annual";
    /// <summary>Mesmo plano, anual para mensal: agendado para o fim do periodo pago.</summary>
    public const string ToMonthly = "to_monthly";
    /// <summary>Gratuito: o plano pago vai ate o fim do periodo (ou sai agora, sem assinatura ou congelado).</summary>
    public const string Cancel = "cancel";
    /// <summary>Mesmo plano e ciclo.</summary>
    public const string Current = "current";
}

public class PlanPreviewInfo
{
    /// <summary>Feature 035: upgrade | downgrade | to_annual | to_monthly | cancel | current (PlanChangeKinds).</summary>
    [JsonPropertyName("changeKind")]
    public string ChangeKind { get; set; } = PlanChangeKinds.Current;

    /// <summary>Feature 035: a troca gera cobranca agora (upgrade e troca para anual, ou plano pago sem assinatura).</summary>
    [JsonPropertyName("chargeNow")]
    public bool ChargeNow { get; set; }

    /// <summary>Feature 035: preco cheio do plano escolhido no ciclo escolhido (0 no Gratuito).</summary>
    [JsonPropertyName("listAmount")]
    public decimal ListAmount { get; set; }

    /// <summary>Feature 035 (research R2): credito dos dias restantes do periodo pago; 0 sem periodo pago em vigor.</summary>
    [JsonPropertyName("prorationCredit")]
    public decimal ProrationCredit { get; set; }

    /// <summary>Feature 035: dias restantes considerados no credito (o dia da troca conta como usado).</summary>
    [JsonPropertyName("prorationDays")]
    public int ProrationDays { get; set; }

    /// <summary>Feature 035: dias do periodo pago em vigor (30 no mensal, 360 no anual); 0 sem credito.</summary>
    [JsonPropertyName("prorationPeriodDays")]
    public int ProrationPeriodDays { get; set; }

    /// <summary>Feature 035: valor efetivamente pago pelo periodo em vigor; 0 sem credito.</summary>
    [JsonPropertyName("paidAmount")]
    public decimal PaidAmount { get; set; }

    /// <summary>Feature 035: total cobrado agora, max(listAmount - prorationCredit, minimo); 0 sem cobranca agora.</summary>
    [JsonPropertyName("totalAmount")]
    public decimal TotalAmount { get; set; }

    /// <summary>Feature 035: o total ficou no minimo de cobranca (R$ 5,00).</summary>
    [JsonPropertyName("minimumApplied")]
    public bool MinimumApplied { get; set; }

    /// <summary>Feature 035: quando a troca passa a valer (fim do periodo pago); nulo quando vale na confirmacao.</summary>
    [JsonPropertyName("effectiveAt")]
    public DateTime? EffectiveAt { get; set; }

    /// <summary>Feature 035: valor da proxima cobranca da assinatura (preco cheio); nulo sem proxima cobranca.</summary>
    [JsonPropertyName("nextChargeAmount")]
    public decimal? NextChargeAmount { get; set; }

    /// <summary>Feature 035: vencimento da proxima cobranca (data de Brasilia); nulo sem proxima cobranca.</summary>
    [JsonPropertyName("nextChargeDate")]
    public DateOnly? NextChargeDate { get; set; }

    [JsonPropertyName("lostFeatures")]
    public List<string> LostFeatures { get; set; } = new();

    [JsonPropertyName("newMonthlyTokens")]
    public long NewMonthlyTokens { get; set; }

    [JsonPropertyName("monthlyRemainingAfter")]
    public long MonthlyRemainingAfter { get; set; }

    [JsonPropertyName("isDowngrade")]
    public bool IsDowngrade { get; set; }
}

/// <summary>Dados do 403 de recurso fora do plano (contracts/api.md).</summary>
public class PlanFeatureUnavailableInfo
{
    [JsonPropertyName("feature")]
    public string Feature { get; set; } = string.Empty;

    [JsonPropertyName("currentPlan")]
    public string CurrentPlan { get; set; } = string.Empty;

    [JsonPropertyName("requiredPlan")]
    public string? RequiredPlan { get; set; }
}

/// <summary>Dados do 409 de troca sem confirmacao.</summary>
public class PlanChangeConfirmationInfo
{
    [JsonPropertyName("lostFeatures")]
    public List<string> LostFeatures { get; set; } = new();
}

public class TokenPackInfo
{
    [JsonPropertyName("tokens")]
    public long Tokens { get; set; }

    [JsonPropertyName("addedBy")]
    public string? AddedBy { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }
}

public class TokenPackInsertInfo
{
    [JsonPropertyName("tokens")]
    public long Tokens { get; set; }
}

public class TokenPackListInfo
{
    [JsonPropertyName("packs")]
    public List<TokenPackInfo> Packs { get; set; } = new();
}

public class AgentImageUploadResultInfo
{
    [JsonPropertyName("imageUrl")]
    public string? ImageUrl { get; set; }

    /// <summary>Feature 030: chave da imagem pronta em uso; nula no envio e na remocao.</summary>
    [JsonPropertyName("imagePreset")]
    public string? ImagePreset { get; set; }
}
