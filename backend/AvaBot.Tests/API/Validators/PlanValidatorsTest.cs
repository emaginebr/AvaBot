using Xunit;
using AvaBot.API.Validators;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.API.Validators;

/// <summary>Troca de plano e pacote de tokens (feature 028).</summary>
public class PlanValidatorsTest
{
    private readonly AgentPlanChangeInfoValidator _change = new(Options.Create(PlansSettings.CreateDefault()));
    private readonly TokenPackInfoValidator _pack = new(Options.Create(PlansSettings.CreateDefault()));

    [Theory]
    [InlineData("basic", "monthly")]
    [InlineData("max", "annual")]
    public void ChangeValidator_ShouldPass_WithAnActivePlanAndACycle(string planKey, string cycle)
    {
        Assert.True(_change.Validate(new AgentPlanChangeInfo { PlanKey = planKey, BillingCycle = cycle }).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("platinum")]
    public void ChangeValidator_ShouldFailWithChooseAPlan_WhenThePlanIsUnknown(string? planKey)
    {
        var result = _change.Validate(new AgentPlanChangeInfo { PlanKey = planKey, BillingCycle = "monthly" });

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Escolha um plano.");
    }

    [Fact]
    public void ChangeValidator_ShouldFailWithChooseAPlan_WhenThePlanIsInactive()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Business)!.Active = false;
        var sut = new AgentPlanChangeInfoValidator(Options.Create(catalog));

        var result = sut.Validate(new AgentPlanChangeInfo { PlanKey = PlanKeys.Business, BillingCycle = "monthly" });

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Escolha um plano.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("mensal")]
    public void ChangeValidator_ShouldFailWithChooseACycle_WhenTheCycleIsInvalid(string? cycle)
    {
        var result = _change.Validate(new AgentPlanChangeInfo { PlanKey = "max", BillingCycle = cycle });

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Escolha mensal ou anual.");
    }

    [Theory]
    [InlineData(2_000_000)]
    [InlineData(5_000_000)]
    [InlineData(10_000_000)]
    public void PackValidator_ShouldPass_ForTheListedPacks(long tokens)
    {
        Assert.True(_pack.Validate(new TokenPackInsertInfo { Tokens = tokens }).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1_000_000)]
    [InlineData(3_000_000)]
    [InlineData(1_000_000)]
    public void PackValidator_ShouldFailWithChooseAPack_ForOtherValues(long tokens)
    {
        var result = _pack.Validate(new TokenPackInsertInfo { Tokens = tokens });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == "Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.");
    }
}
