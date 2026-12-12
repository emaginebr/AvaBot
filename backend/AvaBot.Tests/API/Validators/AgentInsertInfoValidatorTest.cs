using Xunit;
using AvaBot.API.Validators;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.API.Validators;

public class AgentInsertInfoValidatorTest
{
    private readonly AgentInsertInfoValidator _sut;

    public AgentInsertInfoValidatorTest()
    {
        _sut = new AgentInsertInfoValidator(Microsoft.Extensions.Options.Options.Create(AvaBot.DTO.Settings.PlansSettings.CreateDefault()));
    }

    [Fact]
    public void Validate_ShouldPass_WhenAllFieldsValid()
    {
        var info = new AgentInsertInfo
        {
            Name = "Test Agent",
            Description = "Agente de teste",
            PlanKey = PlanKeys.Max,
            BillingCycle = "monthly"
        };

        var result = _sut.Validate(info);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Validate_ShouldFail_WhenNameIsEmpty(string? name)
    {
        var info = new AgentInsertInfo { Name = name!, PlanKey = PlanKeys.Max, BillingCycle = "monthly" };

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
    }

    [Fact]
    public void Validate_ShouldFail_WhenNameExceedsMaxLength()
    {
        var info = new AgentInsertInfo
        {
            Name = new string('a', 261),
            PlanKey = PlanKeys.Max,
            BillingCycle = "monthly"
        };

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
    }

    [Fact]
    public void Validate_ShouldPass_WithOnlyTheName()
    {
        // Feature 027: o prompt saiu do cadastro; o agente nasce com o prompt padrao.
        var info = new AgentInsertInfo { Name = "Agent", PlanKey = PlanKeys.Max, BillingCycle = "monthly" };

        var result = _sut.Validate(info);

        Assert.True(result.IsValid);
    }

    // ---------- Plano e ciclo (feature 028) ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("platinum")]
    [InlineData("MAX")]
    public void Validate_ShouldFailWithChooseAPlan_WhenThePlanIsMissingOrUnknown(string? planKey)
    {
        var info = new AgentInsertInfo { Name = "Agent", PlanKey = planKey, BillingCycle = "monthly" };

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "PlanKey" && e.ErrorMessage == "Escolha um plano.");
    }

    [Fact]
    public void Validate_ShouldFailWithChooseAPlan_WhenThePlanIsInactive()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.Active = false;
        var sut = new AgentInsertInfoValidator(Options.Create(catalog));

        var result = sut.Validate(new AgentInsertInfo { Name = "Agent", PlanKey = PlanKeys.Pro, BillingCycle = "monthly" });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == "Escolha um plano.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("weekly")]
    public void Validate_ShouldFailWithChooseACycle_WhenTheCycleIsMissingOrUnknown(string? cycle)
    {
        var info = new AgentInsertInfo { Name = "Agent", PlanKey = PlanKeys.Max, BillingCycle = cycle };

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "BillingCycle" && e.ErrorMessage == "Escolha mensal ou anual.");
    }

    [Theory]
    [InlineData(PlanKeys.Free, "monthly")]
    [InlineData(PlanKeys.Basic, "annual")]
    [InlineData(PlanKeys.Pro, "monthly")]
    [InlineData(PlanKeys.Business, "annual")]
    [InlineData(PlanKeys.BusinessBI, "monthly")]
    [InlineData(PlanKeys.Max, "annual")]
    public void Validate_ShouldPass_WhenThePlanIsActiveAndTheCycleIsValid(string planKey, string cycle)
    {
        var result = _sut.Validate(new AgentInsertInfo { Name = "Agent", PlanKey = planKey, BillingCycle = cycle });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Validate_ShouldNotRequireTheName_WhenThePlanIsFree(string? name)
    {
        var result = _sut.Validate(new AgentInsertInfo { Name = name!, PlanKey = PlanKeys.Free, BillingCycle = "monthly" });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ShouldRequireTheName_WhenThePlanHasCustomBranding()
    {
        var result = _sut.Validate(new AgentInsertInfo { Name = "", PlanKey = PlanKeys.Basic, BillingCycle = "monthly" });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
    }
    // ---------- Aparencia do widget (feature 039, T013) ----------

    private static AgentInsertInfo ValidInfo() =>
        new() { Name = "Agent", PlanKey = PlanKeys.Max, BillingCycle = "monthly" };

    [Theory]
    [InlineData("#3668FC")]
    [InlineData("#0f766e")]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldPass_WhenTheWidgetColorIsHexOrEmpty(string color)
    {
        var info = ValidInfo();
        info.WidgetColor = color;

        var result = _sut.Validate(info);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("azul")]
    [InlineData("#fff")]
    [InlineData("#12345g")]
    [InlineData("3668fc")]
    [InlineData("#3668fc0")]
    public void Validate_ShouldFailWithInvalidColor_WhenTheWidgetColorIsNotRrGgBb(string color)
    {
        var info = ValidInfo();
        info.WidgetColor = color;

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "WidgetColor"
            && e.ErrorMessage == "Cor inválida. Use o formato #RRGGBB.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Validate_ShouldPass_WhenTheAvatarStyleIsOneToThree(int style)
    {
        var info = ValidInfo();
        info.WidgetAvatarStyle = style;

        Assert.True(_sut.Validate(info).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public void Validate_ShouldFailWithInvalidAvatarStyle_WhenOutOfRange(int style)
    {
        var info = ValidInfo();
        info.WidgetAvatarStyle = style;

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "WidgetAvatarStyle"
            && e.ErrorMessage == "Estilo do avatar inválido.");
    }

    [Fact]
    public void Validate_ShouldPass_WhenTheGreetingHas120Characters()
    {
        var info = ValidInfo();
        info.WidgetGreeting = new string('a', 120);

        Assert.True(_sut.Validate(info).IsValid);
    }

    [Fact]
    public void Validate_ShouldPass_WhenTheGreetingHas120CharactersAfterTrim()
    {
        var info = ValidInfo();
        info.WidgetGreeting = "  " + new string('a', 120) + "  ";

        Assert.True(_sut.Validate(info).IsValid);
    }

    [Fact]
    public void Validate_ShouldFailWithGreetingTooLong_WhenTheGreetingHas121Characters()
    {
        var info = ValidInfo();
        info.WidgetGreeting = new string('a', 121);

        var result = _sut.Validate(info);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "WidgetGreeting"
            && e.ErrorMessage == "A mensagem do balão deve ter até 120 caracteres.");
    }

    [Fact]
    public void Validate_ShouldPass_WhenAllWidgetFieldsAreNull()
    {
        var info = ValidInfo();

        var result = _sut.Validate(info);

        Assert.Null(info.WidgetColor);
        Assert.Null(info.WidgetAvatarStyle);
        Assert.Null(info.WidgetAllowClose);
        Assert.Null(info.WidgetGreeting);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ShouldPass_WhenAllWidgetFieldsAreValid()
    {
        var info = ValidInfo();
        info.WidgetColor = "#0F766E";
        info.WidgetAvatarStyle = 3;
        info.WidgetAllowClose = true;
        info.WidgetGreeting = "Oi! Quer ajuda com seu pedido?";

        Assert.True(_sut.Validate(info).IsValid);
    }
}
