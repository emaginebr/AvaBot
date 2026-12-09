using Microsoft.Extensions.Configuration;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Tests.Application.Services.Payments;

namespace AvaBot.Tests.DTO.Settings;

/// <summary>
/// Feature 033 (T021, research R1): precos novos (Pro 199, Business 399, Business + BI 990), anual derivado do mensal
/// com o desconto, e "Consultoria personalizada" so no Max, como item informativo fora de PlanFeature e lostFeatures.
/// Vale para o catalogo padrao e para a secao Plans do appsettings.json da API.
/// </summary>
public class PlansSettingsTest
{
    public static TheoryData<string, decimal, decimal, decimal, bool> ExpectedPrices() => new()
    {
        // chave, mensal, anual por mes (20% de desconto), anual total, consultoria
        { PlanKeys.Free, 0m, 0m, 0m, false },
        { PlanKeys.Basic, 120m, 96m, 1152m, false },
        { PlanKeys.Pro, 199m, 159.20m, 1910.40m, false },
        { PlanKeys.Business, 399m, 319.20m, 3830.40m, false },
        { PlanKeys.BusinessBI, 990m, 792m, 9504m, false },
        { PlanKeys.Max, 2500m, 2000m, 24000m, true }
    };

    private static PlansSettings FromAppSettings()
    {
        var path = FindApiAppSettings();
        var configuration = new ConfigurationBuilder().AddJsonFile(path, optional: false).Build();
        return configuration.GetSection(PlansSettings.SectionName).Get<PlansSettings>()
            ?? throw new InvalidOperationException("Secao Plans ausente no appsettings.json da API.");
    }

    private static string FindApiAppSettings()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "AvaBot.API", "appsettings.json");
            if (File.Exists(candidate))
                return candidate;
        }
        throw new FileNotFoundException("AvaBot.API/appsettings.json nao encontrado a partir da pasta dos testes.");
    }

    // ---------- Catalogo padrao ----------

    [Theory]
    [MemberData(nameof(ExpectedPrices))]
    public void CreateDefault_ShouldHaveTheNewPrices_AndTheDerivedAnnual(string key, decimal monthly, decimal annualMonthly,
        decimal annualTotal, bool consulting)
    {
        var plan = PlansSettings.CreateDefault().Find(key)!;

        Assert.Equal(monthly, plan.MonthlyPrice);
        Assert.Equal(annualMonthly, plan.AnnualMonthlyPrice);
        Assert.Equal(annualTotal, plan.AnnualTotalPrice);
        Assert.Equal(consulting, plan.Consulting);
    }

    [Fact]
    public void CreateDefault_ShouldOfferConsultingOnlyOnMax()
    {
        var withConsulting = PlansSettings.CreateDefault().Items.Where(p => p.Consulting).Select(p => p.Key);

        Assert.Equal(new[] { PlanKeys.Max }, withConsulting);
    }

    [Theory]
    [InlineData(PlanKeys.Pro, BillingCycle.Monthly, 199)]
    [InlineData(PlanKeys.Pro, BillingCycle.Annual, 1910.40)]
    [InlineData(PlanKeys.Business, BillingCycle.Monthly, 399)]
    [InlineData(PlanKeys.Business, BillingCycle.Annual, 3830.40)]
    [InlineData(PlanKeys.BusinessBI, BillingCycle.Monthly, 990)]
    [InlineData(PlanKeys.BusinessBI, BillingCycle.Annual, 9504)]
    [InlineData(PlanKeys.Free, BillingCycle.Annual, 0)]
    public void ChargeAmount_ShouldComeFromTheCatalog(string key, BillingCycle cycle, double expected)
    {
        var plan = PlansSettings.CreateDefault().Find(key)!;

        Assert.Equal((decimal)expected, AgentPurchaseService.Amount(plan, cycle));
    }

    [Fact]
    public void Consulting_ShouldDefaultToFalse()
    {
        Assert.False(new PlanDefinition().Consulting);
    }

    // ---------- appsettings.json da API (T001) ----------

    [Theory]
    [MemberData(nameof(ExpectedPrices))]
    public void ApiAppSettings_ShouldHaveTheNewPrices_AndConsultingOnlyOnMax(string key, decimal monthly, decimal annualMonthly,
        decimal annualTotal, bool consulting)
    {
        var plan = FromAppSettings().Find(key);

        Assert.NotNull(plan);
        Assert.Equal(monthly, plan!.MonthlyPrice);
        Assert.Equal(annualMonthly, plan.AnnualMonthlyPrice);
        Assert.Equal(annualTotal, plan.AnnualTotalPrice);
        Assert.Equal(consulting, plan.Consulting);
    }

    [Fact]
    public void ApiAppSettings_ShouldMatchTheDefaultCatalog()
    {
        var configured = FromAppSettings();
        var defaults = PlansSettings.CreateDefault();

        Assert.Equal(defaults.Items.Select(p => p.Key), configured.Items.Select(p => p.Key));
        foreach (var plan in defaults.Items)
        {
            var other = configured.Find(plan.Key)!;
            Assert.Equal(plan.MonthlyPrice, other.MonthlyPrice);
            Assert.Equal(plan.AnnualDiscountPercent, other.AnnualDiscountPercent);
            Assert.Equal(plan.MonthlyTokens, other.MonthlyTokens);
            Assert.Equal(plan.Consulting, other.Consulting);
        }
    }

    // ---------- Consultoria fora de PlanFeature e de lostFeatures ----------

    [Fact]
    public void PlanFeature_ShouldNotHaveConsulting()
    {
        Assert.DoesNotContain("Consulting", Enum.GetNames<PlanFeature>());
        Assert.Equal(Enum.GetValues<PlanFeature>().Length, PlanEnumNames.AllFeatures.Count);
    }

    [Fact]
    public void FeatureDiff_BetweenMaxAndBusinessBI_ShouldBeEmpty_SinceConsultingIsNotAFeature()
    {
        var catalog = PlansSettings.CreateDefault();
        var max = catalog.Find(PlanKeys.Max)!;
        var bi = catalog.Find(PlanKeys.BusinessBI)!;

        Assert.Empty(AgentPlanService.RemovedFeatures(max, bi));
        Assert.Empty(AgentPlanService.GainedFeatures(bi, max));
    }

    [Fact]
    public async Task LostFeatures_ShouldNotListConsulting_WhenLeavingMax()
    {
        var ctx = new PaymentTestContext();
        var agent = new Agent { AgentId = PaymentTestContext.AgentId, Name = "Loja", PlanKey = PlanKeys.Max };
        var catalog = ctx.Policy.Catalog;

        var toBi = await ctx.PlanService.LostFeaturesAsync(agent, catalog.Find(PlanKeys.Max)!, catalog.Find(PlanKeys.BusinessBI)!);
        var toFree = await ctx.PlanService.LostFeaturesAsync(agent, catalog.Find(PlanKeys.Max)!, catalog.Find(PlanKeys.Free)!);

        // Max -> Business + BI so perde a consultoria, que nao e recurso: nada a avisar.
        Assert.Empty(toBi);
        // Max -> Gratuito: so os recursos em uso (nome proprio e MCP), nunca a consultoria.
        Assert.Equal(new[] { PlanFeature.CustomBranding, PlanFeature.Mcp }, toFree);
    }

    [Fact]
    public void MinimumPlanFor_ShouldIgnoreConsulting_AndStillFollowTheFeatures()
    {
        var catalog = PlansSettings.CreateDefault();

        Assert.Equal(PlanKeys.BusinessBI, catalog.MinimumPlanFor(PlanFeature.PowerBI)!.Key);
        Assert.Equal(PlanKeys.Business, catalog.MinimumPlanFor(PlanFeature.Mcp)!.Key);
    }

    [Fact]
    public void Has_ShouldBeFalse_ForAnUnknownFeatureValue_EvenOnMax()
    {
        // Um valor fora do enum (como seria uma "consultoria") nunca libera nada.
        Assert.False(PlansSettings.CreateDefault().Find(PlanKeys.Max)!.Has((PlanFeature)99));
    }

    // ---------- Feature 035 (T027): pacotes de tokens ----------

    [Fact]
    public void CreateDefault_ShouldOfferTokenPacksOf2_5And10Millions()
    {
        Assert.Equal(new long[] { 2_000_000, 5_000_000, 10_000_000 }, PlansSettings.CreateDefault().TokenPacks);
    }

    [Fact]
    public void ApiAppSettings_ShouldOfferTokenPacksOf2_5And10Millions()
    {
        Assert.Equal(new long[] { 2_000_000, 5_000_000, 10_000_000 }, FromAppSettings().TokenPacks);
    }

    [Fact]
    public void CreateDefault_ShouldNotOfferTheOneMillionPack()
    {
        Assert.DoesNotContain(1_000_000, PlansSettings.CreateDefault().TokenPacks);
    }
}
