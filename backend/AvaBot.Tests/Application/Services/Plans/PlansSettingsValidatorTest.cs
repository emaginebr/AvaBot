using Xunit;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Tests.Application.Services.Plans;

public class PlansSettingsValidatorTest
{
    private readonly PlansSettingsValidator _sut = new();

    private static IEnumerable<string> Failures(Microsoft.Extensions.Options.ValidateOptionsResult result) =>
        result.Failures ?? Enumerable.Empty<string>();

    [Fact]
    public void Validate_ShouldSucceed_WithTheDefaultCatalog()
    {
        var result = _sut.Validate(null, PlansSettings.CreateDefault());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_ShouldFail_WhenThereAreNoPlans()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Items.Clear();

        var result = _sut.Validate(null, catalog);

        Assert.True(result.Failed);
        Assert.Contains("Plans:Items esta vazio.", Failures(result));
    }

    [Fact]
    public void Validate_ShouldFail_WhenAPlanHasNoKey()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Items.Add(new PlanDefinition { Key = " ", Name = "Sem chave" });

        var result = _sut.Validate(null, catalog);

        Assert.True(result.Failed);
        Assert.Contains("Todo plano precisa de Key.", Failures(result));
    }

    [Fact]
    public void Validate_ShouldFail_WhenAKeyIsRepeated()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Items.Add(new PlanDefinition { Key = PlanKeys.Pro, Name = "Pro 2" });

        var result = _sut.Validate(null, catalog);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("repetidas") && f.Contains(PlanKeys.Pro));
    }

    [Fact]
    public void Validate_ShouldFail_WhenAKeyIsUnknown()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Items.Add(new PlanDefinition { Key = "platinum", Name = "Platinum" });

        var result = _sut.Validate(null, catalog);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("desconhecidas") && f.Contains("platinum"));
    }

    [Theory]
    [InlineData(PlanKeys.Free)]
    [InlineData(PlanKeys.Max)]
    public void Validate_ShouldFail_WhenARequiredPlanIsMissing(string required)
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Items.RemoveAll(p => p.Key == required);

        var result = _sut.Validate(null, catalog);

        Assert.True(result.Failed);
        Assert.Contains($"O plano '{required}' precisa existir e estar ativo.", Failures(result));
    }

    [Theory]
    [InlineData(PlanKeys.Free)]
    [InlineData(PlanKeys.Max)]
    public void Validate_ShouldFail_WhenARequiredPlanIsInactive(string required)
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(required)!.Active = false;

        var result = _sut.Validate(null, catalog);

        Assert.True(result.Failed);
        Assert.Contains($"O plano '{required}' precisa existir e estar ativo.", Failures(result));
    }

    [Fact]
    public void Validate_ShouldSucceed_WhenAnOptionalPlanIsInactive()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.Active = false;

        Assert.True(_sut.Validate(null, catalog).Succeeded);
    }

    [Fact]
    public void Validate_ShouldFail_WhenAPlanHasNoName()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.Name = "";

        var result = _sut.Validate(null, catalog);

        Assert.Contains("Plano 'pro': Name e obrigatorio.", Failures(result));
    }

    [Fact]
    public void Validate_ShouldFail_WhenThePriceIsNegative()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.MonthlyPrice = -1;

        Assert.Contains("Plano 'pro': MonthlyPrice nao pode ser negativo.", Failures(_sut.Validate(null, catalog)));
    }

    [Fact]
    public void Validate_ShouldFail_WhenTheMonthlyTokensAreNegative()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.MonthlyTokens = -1;

        Assert.Contains("Plano 'pro': MonthlyTokens nao pode ser negativo.", Failures(_sut.Validate(null, catalog)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Validate_ShouldFail_WhenTheAnnualDiscountIsOutOfRange(int discount)
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.AnnualDiscountPercent = discount;

        Assert.Contains("Plano 'pro': AnnualDiscountPercent deve ficar entre 0 e 100.", Failures(_sut.Validate(null, catalog)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Validate_ShouldAcceptTheAnnualDiscountLimits(int discount)
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.AnnualDiscountPercent = discount;

        Assert.True(_sut.Validate(null, catalog).Succeeded);
    }

    [Fact]
    public void Validate_ShouldFail_WhenThereAreNoTokenPacks()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.TokenPacks.Clear();

        Assert.Contains("Plans:TokenPacks esta vazio.", Failures(_sut.Validate(null, catalog)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1_000_000)]
    public void Validate_ShouldFail_WhenATokenPackIsNotPositive(long pack)
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.TokenPacks.Add(pack);

        Assert.Contains("Plans:TokenPacks so aceita valores positivos.", Failures(_sut.Validate(null, catalog)));
    }

    [Fact]
    public void AnnualPrices_ShouldApplyTheDiscount()
    {
        var pro = PlansSettings.CreateDefault().Find(PlanKeys.Pro)!;

        // Feature 033: Pro a R$ 199 com 20% no anual.
        Assert.Equal(159.2m, pro.AnnualMonthlyPrice);
        Assert.Equal(1910.4m, pro.AnnualTotalPrice);
    }
}
