namespace AvaBot.DTO;

/// <summary>Ciclo de cobranca do plano do agente (feature 028). Valores novos entram no fim.</summary>
public enum BillingCycle
{
    Monthly = 1,
    Annual = 2
}

/// <summary>Recursos que dependem do plano do agente (feature 028, research R3).</summary>
public enum PlanFeature
{
    CustomBranding = 1,
    Telegram = 2,
    Whatsapp = 3,
    PowerBI = 4,
    Mcp = 5
}

/// <summary>Motivo de uma linha do historico de planos (feature 028, data-model).</summary>
public enum PlanChangeReason
{
    Created = 1,
    Changed = 2,
    Migration = 3
}

/// <summary>Chaves estaveis dos planos do catalogo (research R1).</summary>
public static class PlanKeys
{
    public const string Free = "free";
    public const string Basic = "basic";
    public const string Pro = "pro";
    public const string Business = "business";
    public const string BusinessBI = "business_bi";
    public const string Max = "max";

    public static readonly IReadOnlyList<string> All = new[] { Free, Basic, Pro, Business, BusinessBI, Max };

    /// <summary>Nome fixo do agente nos planos sem personalizacao (FR-006).</summary>
    public const string DefaultAgentName = "Ava";
}

/// <summary>Valores do JSON (camelCase) dos enums de plano.</summary>
public static class PlanEnumNames
{
    public static string ToKey(this BillingCycle cycle) => cycle == BillingCycle.Annual ? "annual" : "monthly";

    public static BillingCycle? ParseBillingCycle(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "monthly" => BillingCycle.Monthly,
        "annual" => BillingCycle.Annual,
        _ => null
    };

    public static string ToKey(this PlanFeature feature) => feature switch
    {
        PlanFeature.CustomBranding => "customBranding",
        PlanFeature.Telegram => "telegram",
        PlanFeature.Whatsapp => "whatsapp",
        PlanFeature.PowerBI => "powerBI",
        PlanFeature.Mcp => "mcp",
        _ => feature.ToString()
    };

    public static PlanFeature? ParseFeature(string? value) => value?.Trim() switch
    {
        "customBranding" => PlanFeature.CustomBranding,
        "telegram" => PlanFeature.Telegram,
        "whatsapp" => PlanFeature.Whatsapp,
        "powerBI" => PlanFeature.PowerBI,
        "mcp" => PlanFeature.Mcp,
        _ => null
    };

    /// <summary>Nome do recurso na mensagem de recusa (contracts/api.md).</summary>
    public static string Label(this PlanFeature feature) => feature switch
    {
        PlanFeature.CustomBranding => "a personalização de nome e imagem",
        PlanFeature.Telegram => "o Telegram",
        PlanFeature.Whatsapp => "o WhatsApp",
        PlanFeature.PowerBI => "o Power BI",
        PlanFeature.Mcp => "o MCP",
        _ => feature.ToString()
    };

    /// <summary>Nome do recurso sem artigo, para listas (emails da feature 031).</summary>
    public static string DisplayName(this PlanFeature feature) => feature switch
    {
        PlanFeature.CustomBranding => "Nome e imagem personalizados",
        PlanFeature.Telegram => "Telegram",
        PlanFeature.Whatsapp => "WhatsApp",
        PlanFeature.PowerBI => "Power BI",
        PlanFeature.Mcp => "MCP",
        _ => feature.ToString()
    };

    public static string ToKey(this PlanChangeReason reason) => reason switch
    {
        PlanChangeReason.Created => "created",
        PlanChangeReason.Changed => "changed",
        PlanChangeReason.Migration => "migration",
        _ => reason.ToString().ToLowerInvariant()
    };

    public static PlanChangeReason? ParseReason(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "created" => PlanChangeReason.Created,
        "changed" => PlanChangeReason.Changed,
        "migration" => PlanChangeReason.Migration,
        _ => null
    };

    /// <summary>Todos os recursos, na ordem de exibicao.</summary>
    public static readonly IReadOnlyList<PlanFeature> AllFeatures = new[]
    {
        PlanFeature.CustomBranding, PlanFeature.Telegram, PlanFeature.Whatsapp, PlanFeature.PowerBI, PlanFeature.Mcp
    };
}
