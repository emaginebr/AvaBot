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

public class PlanPreviewInfo
{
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
