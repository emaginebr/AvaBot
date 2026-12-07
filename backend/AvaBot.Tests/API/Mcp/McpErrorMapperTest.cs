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
}
