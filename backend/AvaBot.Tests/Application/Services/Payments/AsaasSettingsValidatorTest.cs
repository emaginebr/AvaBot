using AvaBot.Application.Services.Payments;
using AvaBot.DTO.Settings;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>Feature 032 (research R2): sem chave o pagamento fica desligado e a API sobe; com chave, valida.</summary>
public class AsaasSettingsValidatorTest
{
    private readonly AsaasSettingsValidator _sut = new();

    [Fact]
    public void Validate_ShouldSucceed_WhenThereIsNoKey_PaymentDisabled()
    {
        var result = _sut.Validate(null, new AsaasSettings { Environment = AsaasEnvironment.Production });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_ShouldSucceed_WithAValidSandboxConfiguration()
    {
        var result = _sut.Validate(null, new AsaasSettings { ApiKey = "$aact_hmlg_abc", WebhookToken = "x" });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_ShouldFail_WithTheKeyOfAnotherEnvironment_WithoutTheKeyInTheMessage()
    {
        var result = _sut.Validate(null, new AsaasSettings
        {
            Environment = AsaasEnvironment.Production,
            ApiKey = "$aact_hmlg_segredo123",
            WebhookToken = "x"
        });

        Assert.True(result.Failed);
        Assert.DoesNotContain("segredo123", result.FailureMessage);
        Assert.Contains("Produção", result.FailureMessage);
    }
}
