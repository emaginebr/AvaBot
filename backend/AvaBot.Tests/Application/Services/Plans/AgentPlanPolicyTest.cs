using Xunit;
using Moq;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.Application.Services.Plans;

public class AgentPlanPolicyTest
{
    private static AgentPlanPolicy CreateSut(PlansSettings? catalog = null, ILogger<AgentPlanPolicy>? logger = null) =>
        new(Options.Create(catalog ?? PlansSettings.CreateDefault()), logger ?? NullLogger<AgentPlanPolicy>.Instance);

    private static Agent AgentOn(string planKey, string name = "Loja") =>
        new() { AgentId = 5, Name = name, Slug = "loja", PlanKey = planKey };

    // ---------- Plano x recurso (data-model.md) ----------

    public static TheoryData<string, PlanFeature, bool> Matrix()
    {
        // free, basic, pro, business, business_bi, max
        var table = new Dictionary<PlanFeature, bool[]>
        {
            [PlanFeature.CustomBranding] = [false, true, true, true, true, true],
            [PlanFeature.Telegram] = [false, false, true, true, true, true],
            [PlanFeature.Whatsapp] = [false, false, false, true, true, true],
            [PlanFeature.PowerBI] = [false, false, false, false, true, true],
            [PlanFeature.Mcp] = [false, false, false, true, true, true]
        };

        var data = new TheoryData<string, PlanFeature, bool>();
        for (var i = 0; i < PlanKeys.All.Count; i++)
            foreach (var (feature, values) in table)
                data.Add(PlanKeys.All[i], feature, values[i]);
        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Has_ShouldFollowTheCatalog_ForEveryPlanAndFeature(string planKey, PlanFeature feature, bool expected)
    {
        var sut = CreateSut();

        Assert.Equal(expected, sut.Has(AgentOn(planKey), feature));
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Ensure_ShouldThrowOnlyWhenThePlanLacksTheFeature(string planKey, PlanFeature feature, bool expected)
    {
        var sut = CreateSut();

        var ex = Record.Exception(() => sut.Ensure(AgentOn(planKey), feature));

        if (expected)
            Assert.Null(ex);
        else
            Assert.IsType<PlanFeatureUnavailableException>(ex);
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Features_ShouldExposeTheSameFlagsAsHas(string planKey, PlanFeature feature, bool expected)
    {
        var features = CreateSut().Features(AgentOn(planKey));

        var actual = feature switch
        {
            PlanFeature.CustomBranding => features.CustomBranding,
            PlanFeature.Telegram => features.Telegram,
            PlanFeature.Whatsapp => features.Whatsapp,
            PlanFeature.PowerBI => features.PowerBI,
            PlanFeature.Mcp => features.Mcp,
            _ => throw new ArgumentOutOfRangeException(nameof(feature))
        };
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(PlanKeys.Free, 0)]
    [InlineData(PlanKeys.Basic, 0)]
    [InlineData(PlanKeys.Pro, 1_000_000)]
    [InlineData(PlanKeys.Business, 3_000_000)]
    [InlineData(PlanKeys.BusinessBI, 5_000_000)]
    [InlineData(PlanKeys.Max, 10_000_000)]
    public void Get_ShouldReturnTheMonthlyTokensOfThePlan(string planKey, long tokens)
    {
        Assert.Equal(tokens, CreateSut().Get(AgentOn(planKey)).MonthlyTokens);
    }

    // ---------- Mensagem e plano minimo ----------

    [Theory]
    [InlineData(PlanKeys.Basic, PlanFeature.Telegram, "O plano Basic não inclui o Telegram. Disponível a partir do plano Pro.", PlanKeys.Pro)]
    [InlineData(PlanKeys.Pro, PlanFeature.Whatsapp, "O plano Pro não inclui o WhatsApp. Disponível a partir do plano Business.", PlanKeys.Business)]
    [InlineData(PlanKeys.Business, PlanFeature.PowerBI, "O plano Business não inclui o Power BI. Disponível a partir do plano Business + BI.", PlanKeys.BusinessBI)]
    [InlineData(PlanKeys.Pro, PlanFeature.Mcp, "O plano Pro não inclui o MCP. Disponível a partir do plano Business.", PlanKeys.Business)]
    public void Ensure_ShouldExplainTheCurrentAndTheMinimumPlan(string planKey, PlanFeature feature, string message, string requiredPlan)
    {
        var ex = Assert.Throws<PlanFeatureUnavailableException>(() => CreateSut().Ensure(AgentOn(planKey), feature));

        Assert.Equal(message, ex.Message);
        Assert.Equal(feature, ex.Feature);
        Assert.Equal(planKey, ex.CurrentPlanKey);
        Assert.Equal(requiredPlan, ex.RequiredPlanKey);
        var info = ex.ToInfo();
        Assert.Equal(feature.ToKey(), info.Feature);
        Assert.Equal(planKey, info.CurrentPlan);
        Assert.Equal(requiredPlan, info.RequiredPlan);
    }

    [Fact]
    public void Ensure_ShouldUseTheFreeBrandingMessage_WhenTheFreePlanTriesToCustomize()
    {
        var ex = Assert.Throws<PlanFeatureUnavailableException>(() =>
            CreateSut().Ensure(AgentOn(PlanKeys.Free), PlanFeature.CustomBranding));

        Assert.Equal(PlanFeatureUnavailableException.FreeBrandingMessage, ex.Message);
        Assert.Equal(PlanKeys.Basic, ex.RequiredPlanKey);
    }

    [Fact]
    public void MinimumPlanFor_ShouldSkipInactivePlans()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.Active = false;
        var sut = CreateSut(catalog);

        var ex = Assert.Throws<PlanFeatureUnavailableException>(() => sut.Ensure(AgentOn(PlanKeys.Basic), PlanFeature.Telegram));

        Assert.Equal(PlanKeys.Business, ex.RequiredPlanKey);
        Assert.Equal("O plano Basic não inclui o Telegram. Disponível a partir do plano Business.", ex.Message);
    }

    [Fact]
    public void MinimumPlanFor_ShouldFollowTheOrder_NotTheListPosition()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Items.Reverse();

        Assert.Equal(PlanKeys.Pro, catalog.MinimumPlanFor(PlanFeature.Telegram)!.Key);
        Assert.Equal(PlanKeys.Basic, catalog.MinimumPlanFor(PlanFeature.CustomBranding)!.Key);
    }

    [Fact]
    public void Ensure_ShouldOmitTheMinimumPlan_WhenNoActivePlanIncludesTheFeature()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.BusinessBI)!.Active = false;
        catalog.Find(PlanKeys.Max)!.Active = false;
        var sut = CreateSut(catalog);

        var ex = Assert.Throws<PlanFeatureUnavailableException>(() => sut.Ensure(AgentOn(PlanKeys.Business), PlanFeature.PowerBI));

        Assert.Equal("O plano Business não inclui o Power BI.", ex.Message);
        Assert.Null(ex.RequiredPlanKey);
    }

    [Fact]
    public void Has_ShouldStillHonorAnInactivePlanOfTheAgent()
    {
        // Plano retirado (Active=false) continua valendo para quem ja esta nele (FR-004).
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.Active = false;

        Assert.True(CreateSut(catalog).Has(AgentOn(PlanKeys.Pro), PlanFeature.Telegram));
    }

    // ---------- Chave desconhecida ----------

    [Theory]
    [InlineData("platinum")]
    [InlineData("")]
    [InlineData("MAX")]
    public void Get_ShouldTreatAnUnknownKeyAsFree_AndLogAnError(string planKey)
    {
        var logger = new Mock<ILogger<AgentPlanPolicy>>();
        var sut = CreateSut(logger: logger.Object);
        var agent = AgentOn(planKey);

        var plan = sut.Get(agent);

        Assert.Equal(PlanKeys.Free, plan.Key);
        foreach (var feature in PlanEnumNames.AllFeatures)
            Assert.False(sut.Has(agent, feature));
        logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.AtLeastOnce);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("nao-existe")]
    public void GetByKey_ShouldTreatAnUnknownKeyAsFree(string? planKey)
    {
        Assert.Equal(PlanKeys.Free, CreateSut().Get(planKey).Key);
    }

    [Fact]
    public void Get_ShouldFallBackToABuiltInFree_WhenTheCatalogHasNoFreePlan()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Items.RemoveAll(p => p.Key == PlanKeys.Free);
        var sut = CreateSut(catalog);

        var plan = sut.Get(AgentOn("desconhecido"));

        Assert.Equal(PlanKeys.Free, plan.Key);
        Assert.Equal(0, plan.MonthlyTokens);
        Assert.False(plan.CustomBranding);
    }

    [Fact]
    public void Constructor_ShouldUseTheDefaultCatalog_WhenTheSectionIsEmpty()
    {
        var sut = CreateSut(new PlansSettings());

        Assert.Equal(6, sut.Catalog.Items.Count);
        Assert.True(sut.Has(AgentOn(PlanKeys.Max), PlanFeature.PowerBI));
    }

    [Fact]
    public void Allows_ShouldReadTheCatalogFromConfiguration_AndTreatUnknownAsFree()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plans:TokenPacks:0"] = "1000000",
            ["Plans:Items:0:Key"] = "free",
            ["Plans:Items:0:Name"] = "Gratuito",
            ["Plans:Items:1:Key"] = "max",
            ["Plans:Items:1:Name"] = "Max",
            ["Plans:Items:1:PowerBI"] = "true"
        }).Build();

        Assert.True(AgentPlanPolicy.Allows(config, AgentOn(PlanKeys.Max), PlanFeature.PowerBI));
        Assert.False(AgentPlanPolicy.Allows(config, AgentOn(PlanKeys.Free), PlanFeature.PowerBI));
        Assert.False(AgentPlanPolicy.Allows(config, AgentOn("platinum"), PlanFeature.PowerBI));
    }

    [Fact]
    public void Allows_ShouldUseTheDefaultCatalog_WhenThereIsNoPlansSection()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        Assert.True(AgentPlanPolicy.Allows(config, AgentOn(PlanKeys.BusinessBI), PlanFeature.PowerBI));
        Assert.False(AgentPlanPolicy.Allows(config, AgentOn(PlanKeys.Business), PlanFeature.PowerBI));
    }

    // ---------- Nome efetivo ----------

    [Theory]
    [InlineData(PlanKeys.Free, "Ava")]
    [InlineData("desconhecido", "Ava")]
    [InlineData(PlanKeys.Basic, "Loja Azul")]
    [InlineData(PlanKeys.Pro, "Loja Azul")]
    [InlineData(PlanKeys.Max, "Loja Azul")]
    public void EffectiveName_ShouldBeAvaWithoutCustomBranding(string planKey, string expected)
    {
        Assert.Equal(expected, CreateSut().EffectiveName(AgentOn(planKey, "Loja Azul")));
    }

    [Fact]
    public void Apply_ShouldFillPlanCycleDisplayNameAndFeatures()
    {
        var agent = AgentOn(PlanKeys.Free, "Loja Azul");
        agent.BillingCycle = BillingCycle.Annual;
        var info = new AgentInfo();

        CreateSut().Apply(info, agent);

        Assert.Equal(PlanKeys.Free, info.PlanKey);
        Assert.Equal("Gratuito", info.PlanName);
        Assert.Equal("annual", info.BillingCycle);
        Assert.Equal("Ava", info.DisplayName);
        Assert.False(info.Features!.CustomBranding);
        Assert.False(info.Features.Mcp);
    }

    [Fact]
    public void ApplyMcpSummary_ShouldFillThePlanAndTheMcpFlag()
    {
        var info = new AgentMcpSummaryInfo();

        CreateSut().Apply(info, AgentOn(PlanKeys.Business));

        Assert.Equal(PlanKeys.Business, info.Plano!.Key);
        Assert.Equal("Business", info.Plano.Nome);
        Assert.True(info.Mcp);
    }

    // ---------- Conta congelada (feature 033, T015, research R4) ----------

    private static readonly DateTime FrozenNow = new(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc);

    private static Agent PaidAgent(string planKey, DateTime renewsAt) =>
        new() { AgentId = 5, Name = "Loja", Slug = "loja", PlanKey = planKey, PlanRenewsAt = renewsAt };

    private static AgentSubscription Subscription(AgentSubscriptionStatus status) =>
        new() { AgentSubscriptionId = 1, AgentId = 5, PlanKey = PlanKeys.Business, Status = status };

    [Theory]
    [InlineData(null)]
    [InlineData(AgentSubscriptionStatus.Active)]
    [InlineData(AgentSubscriptionStatus.Overdue)]
    [InlineData(AgentSubscriptionStatus.Canceled)]
    public void IsFrozen_ShouldBeFalse_OnTheFreePlan_EvenWithThePeriodOver(AgentSubscriptionStatus? status)
    {
        var agent = PaidAgent(PlanKeys.Free, FrozenNow.AddDays(-40));

        Assert.False(CreateSut().IsFrozen(agent, status is { } s ? Subscription(s) : null, FrozenNow));
    }

    [Theory]
    [InlineData(PlanKeys.Basic)]
    [InlineData(PlanKeys.Pro)]
    [InlineData(PlanKeys.Business)]
    [InlineData(PlanKeys.BusinessBI)]
    [InlineData(PlanKeys.Max)]
    public void IsFrozen_ShouldBeFalse_WhilePaid(string planKey)
    {
        var agent = PaidAgent(planKey, FrozenNow.AddSeconds(1));

        Assert.False(CreateSut().IsFrozen(agent, Subscription(AgentSubscriptionStatus.Active), FrozenNow));
        Assert.False(CreateSut().IsFrozen(agent, Subscription(AgentSubscriptionStatus.Overdue), FrozenNow));
        Assert.False(CreateSut().IsFrozen(agent, null, FrozenNow));
    }

    [Theory]
    [InlineData(AgentSubscriptionStatus.Active)]
    [InlineData(AgentSubscriptionStatus.Overdue)]
    public void IsFrozen_ShouldBeTrue_WhenThePaidPeriodEnded_WithAnActiveOrOverdueSubscription(AgentSubscriptionStatus status)
    {
        var agent = PaidAgent(PlanKeys.Business, FrozenNow.AddDays(-1));

        Assert.True(CreateSut().IsFrozen(agent, Subscription(status), FrozenNow));
    }

    [Fact]
    public void IsFrozen_ShouldBeTrue_ExactlyAtTheEndOfTheCoverage()
    {
        // plan_renews_at <= agora: 00:00 de Brasilia do dia seguinte ao vencimento ja congela.
        var agent = PaidAgent(PlanKeys.Pro, FrozenNow);

        Assert.True(CreateSut().IsFrozen(agent, Subscription(AgentSubscriptionStatus.Active), FrozenNow));
    }

    [Fact]
    public void IsFrozen_ShouldBeFalse_WhenTheSubscriptionWasCanceled()
    {
        var agent = PaidAgent(PlanKeys.Business, FrozenNow.AddDays(-1));

        Assert.False(CreateSut().IsFrozen(agent, Subscription(AgentSubscriptionStatus.Canceled), FrozenNow));
    }

    [Fact]
    public void IsFrozen_ShouldBeTrue_OnAPaidPlanWithoutSubscription_AfterThePeriod()
    {
        var agent = PaidAgent(PlanKeys.Pro, FrozenNow.AddDays(-3));

        Assert.True(CreateSut().IsFrozen(agent, null, FrozenNow));
    }

    [Fact]
    public void IsFrozen_ShouldTreatAnUnknownPlanKeyAsPaid()
    {
        // Chave fora do catalogo nao e o Gratuito: vencida, congela (nunca libera mais do que o devido).
        var agent = PaidAgent("desconhecido", FrozenNow.AddDays(-1));

        Assert.True(CreateSut().IsFrozen(agent, null, FrozenNow));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("free", false)]
    [InlineData(" free ", false)]
    [InlineData("basic", true)]
    [InlineData("max", true)]
    public void IsPaidPlan_ShouldBeAnyKeyButFree(string? planKey, bool expected)
    {
        Assert.Equal(expected, AgentPlanPolicy.IsPaidPlan(planKey));
    }
}
