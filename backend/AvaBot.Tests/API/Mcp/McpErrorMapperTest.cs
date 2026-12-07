using Xunit;
using AvaBot.API.Mcp;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.API.Mcp;

public class McpErrorMapperTest
{
    [Fact]
    public void ToMessage_ShouldUseTheUnavailableSentence_WhenTheQuotaIsExhausted()
    {
        var message = McpErrorMapper.ToMessage(new TokenQuotaExceededException(12), "testar_agente");

        Assert.Equal(AiServiceUnavailable.Message, message);
        Assert.DoesNotContain("12", message);
    }

    [Fact]
    public void ToMessage_ShouldUseTheUnavailableSentence_WhenAvaBotModelsAreNotConfigured()
    {
        var message = McpErrorMapper.ToMessage(new AvaBotModelsNotConfiguredException(), "testar_agente");

        Assert.Equal(AiServiceUnavailable.Message, message);
        Assert.DoesNotContain("AvaBotModels", message);
    }

    [Fact]
    public void IsKnown_ShouldTreatQuotaExceededAsKnown()
    {
        Assert.True(McpErrorMapper.IsKnown(new TokenQuotaExceededException(12)));
    }

    [Fact]
    public void ToMessage_ShouldKeepTheMessage_ForOtherKnownErrors()
    {
        Assert.Equal(MissingAiKeyException.DefaultMessage, McpErrorMapper.ToMessage(new MissingAiKeyException(), "testar_agente"));
    }

    [Fact]
    public void ToMessage_ShouldHideUnknownErrors()
    {
        Assert.Equal(McpErrorMapper.InternalErrorMessage("x"), McpErrorMapper.ToMessage(new NullReferenceException("detalhe"), "x"));
    }

    // ---------- Plano (feature 028) ----------

    private static AvaBot.Application.Services.Plans.PlanFeatureUnavailableException PlanError(string current, AvaBot.DTO.PlanFeature feature)
    {
        var catalog = AvaBot.DTO.Settings.PlansSettings.CreateDefault();
        return new(feature, catalog.Find(current)!, catalog.MinimumPlanFor(feature));
    }

    [Fact]
    public void ToMessage_ShouldReturnThePlanMessage_WhenTheFeatureIsOutOfThePlan()
    {
        var message = McpErrorMapper.ToMessage(PlanError("basic", AvaBot.DTO.PlanFeature.Mcp), "obter_agente");

        Assert.Equal("O plano Basic não inclui o MCP. Disponível a partir do plano Business.", message);
    }

    [Fact]
    public void ToMessage_ShouldReturnTheFreeBrandingMessage()
    {
        var message = McpErrorMapper.ToMessage(PlanError("free", AvaBot.DTO.PlanFeature.CustomBranding), "atualizar_agente");

        Assert.Equal(AvaBot.Application.Services.Plans.PlanFeatureUnavailableException.FreeBrandingMessage, message);
    }

    [Fact]
    public void IsKnown_ShouldTreatPlanFeatureUnavailableAsKnown()
    {
        Assert.True(McpErrorMapper.IsKnown(PlanError("pro", AvaBot.DTO.PlanFeature.Whatsapp)));
    }

    [Fact]
    public void ToMessage_ShouldReturnTheConfirmationMessage_WhenThePlanChangeNeedsConfirmation()
    {
        var ex = new AvaBot.Application.Services.Plans.PlanChangeConfirmationRequiredException(
            [AvaBot.DTO.PlanFeature.Telegram, AvaBot.DTO.PlanFeature.PowerBI, AvaBot.DTO.PlanFeature.Mcp]);

        Assert.Equal("Confirme a troca: o Telegram, o Power BI e o MCP serão desligados.", McpErrorMapper.ToMessage(ex, "x"));
    }
}
