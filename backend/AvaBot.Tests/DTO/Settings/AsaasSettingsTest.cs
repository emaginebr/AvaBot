using AvaBot.DTO.Settings;

namespace AvaBot.Tests.DTO.Settings;

/// <summary>Feature 032 (research R1/R2): ambiente, URL, chave do ambiente certo e mensagens sem a chave.</summary>
public class AsaasSettingsTest
{
    private const string SandboxKey = "$aact_hmlg_FAKE0000000000000000000000000000000000000000000000";
    private const string ProductionKey = "$aact_prod_FAKE0000000000000000000000000000000000000000000000";

    private static AsaasSettings Valid(AsaasEnvironment environment = AsaasEnvironment.Sandbox) => new()
    {
        Environment = environment,
        ApiKey = environment == AsaasEnvironment.Production ? ProductionKey : SandboxKey,
        WebhookToken = "token-do-webhook"
    };

    [Fact]
    public void Defaults_ShouldBeSandbox_Unconfigured_WithUserAgentAndTimeout()
    {
        var settings = new AsaasSettings();

        Assert.Equal(AsaasEnvironment.Sandbox, settings.Environment);
        Assert.False(settings.IsConfigured);
        Assert.False(settings.IsProduction);
        Assert.Equal("AvaBot", settings.UserAgent);
        Assert.Equal(30, settings.TimeoutSeconds);
        Assert.Equal("Asaas", AsaasSettings.SectionName);
    }

    [Theory]
    [InlineData(AsaasEnvironment.Sandbox, "https://api-sandbox.asaas.com/v3/")]
    [InlineData(AsaasEnvironment.Production, "https://api.asaas.com/v3/")]
    public void ResolveApiUrl_ShouldUseTheEnvironmentUrl_WhenApiUrlIsEmpty(AsaasEnvironment environment, string expected)
    {
        Assert.Equal(expected, new AsaasSettings { Environment = environment }.ResolveApiUrl());
        Assert.Equal(expected, new AsaasSettings { Environment = environment, ApiUrl = "  " }.ResolveApiUrl());
    }

    [Fact]
    public void ResolveApiUrl_ShouldUseTheOverride_WithTrailingSlash()
    {
        var settings = new AsaasSettings { ApiUrl = " https://proxy.exemplo.com/v3 " };

        Assert.Equal("https://proxy.exemplo.com/v3/", settings.ResolveApiUrl());
    }

    [Theory]
    [InlineData(AsaasEnvironment.Sandbox)]
    [InlineData(AsaasEnvironment.Production)]
    public void Validate_ShouldAccept_TheKeyOfTheSameEnvironment(AsaasEnvironment environment)
    {
        Assert.Empty(Valid(environment).Validate());
    }

    [Fact]
    public void Validate_ShouldRefuseASandboxKey_InProduction_WithoutEchoingTheKey()
    {
        var settings = Valid(AsaasEnvironment.Production);
        settings.ApiKey = SandboxKey;

        var errors = settings.Validate();

        var error = Assert.Single(errors);
        Assert.Contains("não é uma chave de Produção", error);
        Assert.DoesNotContain(SandboxKey, error);
        Assert.DoesNotContain("$aact", error);
    }

    [Fact]
    public void Validate_ShouldRefuseAProductionKey_InSandbox_WithoutEchoingTheKey()
    {
        var settings = Valid();
        settings.ApiKey = ProductionKey;

        var error = Assert.Single(settings.Validate());

        Assert.Contains("não é uma chave de Sandbox", error);
        Assert.DoesNotContain(ProductionKey, error);
        Assert.DoesNotContain("$aact", error);
    }

    [Fact]
    public void Validate_ShouldListEveryProblem_WithoutTheSecrets()
    {
        var settings = new AsaasSettings
        {
            ApiKey = "chave-qualquer-secreta",
            WebhookToken = " ",
            ApiUrl = "http://api-sandbox.asaas.com/v3/",
            TimeoutSeconds = 0,
            UserAgent = ""
        };

        var errors = settings.Validate();

        Assert.Equal(5, errors.Count);
        Assert.Contains(errors, e => e.Contains("Asaas:ApiKey"));
        Assert.Contains(errors, e => e.Contains("Asaas:WebhookToken"));
        Assert.Contains(errors, e => e.Contains("HTTPS"));
        Assert.Contains(errors, e => e.Contains("TimeoutSeconds"));
        Assert.Contains(errors, e => e.Contains("UserAgent"));
        Assert.All(errors, e => Assert.DoesNotContain("chave-qualquer-secreta", e));
    }

    [Fact]
    public void Validate_ShouldRequireTheKey_WhenItIsEmpty()
    {
        var settings = Valid();
        settings.ApiKey = "   ";

        Assert.False(settings.IsConfigured);
        Assert.Contains(settings.Validate(), e => e.Contains("Asaas:ApiKey é obrigatório"));
    }
}
