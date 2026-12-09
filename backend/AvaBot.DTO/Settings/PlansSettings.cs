namespace AvaBot.DTO.Settings;

/// <summary>
/// Catalogo de planos (feature 028, research R1): secao "Plans" do appsettings. O agente guarda so a
/// chave. Um plano nunca sai da configuracao: retirar = Active false (FR-004).
/// </summary>
public class PlansSettings
{
    public const string SectionName = "Plans";

    /// <summary>Pacotes de tokens avulsos aceitos (research R8).</summary>
    public List<long> TokenPacks { get; set; } = new();

    public List<PlanDefinition> Items { get; set; } = new();

    public PlanDefinition? Find(string? key) =>
        string.IsNullOrWhiteSpace(key)
            ? null
            : Items.FirstOrDefault(p => string.Equals(p.Key, key.Trim(), StringComparison.Ordinal));

    /// <summary>Planos ativos, na ordem de exibicao.</summary>
    public IReadOnlyList<PlanDefinition> Active =>
        Items.Where(p => p.Active).OrderBy(p => p.Order).ToList();

    /// <summary>O primeiro plano ativo (em Order) que inclui o recurso; nulo se nenhum inclui.</summary>
    public PlanDefinition? MinimumPlanFor(PlanFeature feature) =>
        Active.FirstOrDefault(p => p.Has(feature));

    /// <summary>
    /// Catalogo inicial (data-model.md). So e usado quando a secao Plans nao existe (testes, calibracao
    /// local); a API valida na subida que a secao esta configurada.
    /// </summary>
    public static PlansSettings CreateDefault() => new()
    {
        TokenPacks = new List<long> { 2_000_000, 5_000_000, 10_000_000 },
        Items = new List<PlanDefinition>
        {
            new() { Key = PlanKeys.Free, Name = "Gratuito", MonthlyPrice = 0, AnnualDiscountPercent = 0, MonthlyTokens = 0, Order = 1 },
            new() { Key = PlanKeys.Basic, Name = "Basic", MonthlyPrice = 120, AnnualDiscountPercent = 20, MonthlyTokens = 0, CustomBranding = true, Order = 2 },
            new() { Key = PlanKeys.Pro, Name = "Pro", MonthlyPrice = 199, AnnualDiscountPercent = 20, MonthlyTokens = 1_000_000, CustomBranding = true, Telegram = true, Order = 3 },
            new() { Key = PlanKeys.Business, Name = "Business", MonthlyPrice = 399, AnnualDiscountPercent = 20, MonthlyTokens = 3_000_000, CustomBranding = true, Telegram = true, Whatsapp = true, Mcp = true, Order = 4 },
            new() { Key = PlanKeys.BusinessBI, Name = "Business + BI", MonthlyPrice = 990, AnnualDiscountPercent = 20, MonthlyTokens = 5_000_000, CustomBranding = true, Telegram = true, Whatsapp = true, PowerBI = true, Mcp = true, Order = 5 },
            new() { Key = PlanKeys.Max, Name = "Max", MonthlyPrice = 2500, AnnualDiscountPercent = 20, MonthlyTokens = 10_000_000, CustomBranding = true, Telegram = true, Whatsapp = true, PowerBI = true, Mcp = true, Consulting = true, Order = 6 }
        }
    };

    /// <summary>O proprio catalogo ou, se vazio, o catalogo inicial.</summary>
    public PlansSettings OrDefault() => Items.Count > 0 ? this : CreateDefault();
}

public class PlanDefinition
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Preco mensal em BRL.</summary>
    public decimal MonthlyPrice { get; set; }
    public decimal AnnualDiscountPercent { get; set; }
    public long MonthlyTokens { get; set; }
    public bool CustomBranding { get; set; }
    public bool Telegram { get; set; }
    public bool Whatsapp { get; set; }
    public bool PowerBI { get; set; }
    public bool Mcp { get; set; }
    /// <summary>
    /// Feature 033 (research R1): item informativo "Consultoria personalizada" (so no Max). Nao e um PlanFeature:
    /// nao libera nem bloqueia nada e nao entra em lostFeatures nem em MinimumPlanFor.
    /// </summary>
    public bool Consulting { get; set; }
    public bool Active { get; set; } = true;
    public int Order { get; set; }

    /// <summary>Preco por mes no ciclo anual, arredondado a 2 casas (data-model).</summary>
    public decimal AnnualMonthlyPrice =>
        Math.Round(MonthlyPrice * (1 - AnnualDiscountPercent / 100m), 2, MidpointRounding.AwayFromZero);

    public decimal AnnualTotalPrice => AnnualMonthlyPrice * 12;

    public bool Has(PlanFeature feature) => feature switch
    {
        PlanFeature.CustomBranding => CustomBranding,
        PlanFeature.Telegram => Telegram,
        PlanFeature.Whatsapp => Whatsapp,
        PlanFeature.PowerBI => PowerBI,
        PlanFeature.Mcp => Mcp,
        _ => false
    };
}
