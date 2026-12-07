using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Imagem do agente (feature 028, US5, contracts/api.md): envio pelo dono (multipart, campo "file"),
/// leitura publica com ETag e 304, remocao. Gratuito nao aceita imagem.
/// </summary>
public class AgentImageControllerTest : TestBase
{
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private async Task<AgentResponse> CreateAgentAsync(string planKey = "basic")
    {
        var response = await Api("agents").PostJsonAsync(new
        {
            name = $"Imagem {Guid.NewGuid():N}"[..20],
            planKey,
            billingCycle = "monthly"
        });
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    /// <summary>Bytes com o cabecalho de PNG; o conteudo extra muda o sha256 a cada chamada.</summary>
    private static byte[] Png(int size = 256)
    {
        var content = new byte[size];
        PngHeader.CopyTo(content, 0);
        Random.Shared.NextBytes(content.AsSpan(PngHeader.Length));
        return content;
    }

    private static Task<IFlurlResponse> UploadAsync(IFlurlRequest request, byte[] content, string fileName = "avatar.png", string contentType = "image/png")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return request.SendAsync(HttpMethod.Put, form);
    }

    [Fact]
    public async Task Upload_ShouldStoreTheImage_AndPublishTheImageUrl()
    {
        var agent = await CreateAgentAsync();

        var response = await UploadAsync(Api($"agents/{agent.AgentId}/image"), Png());

        response.StatusCode.Should().Be(200);
        var imageUrl = (await response.GetJsonAsync<ApiResult<JsonElement>>()).Dados.GetProperty("imageUrl").GetString();
        imageUrl.Should().StartWith($"/agents/{agent.Slug}/image?v=");

        var info = (await Api($"agents/{agent.Slug}").GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        info.GetProperty("imageUrl").GetString().Should().Be(imageUrl);

        using var anonymous = new FlurlClient(Settings.BaseUrl);
        var chatConfig = (await anonymous.Request($"agents/{agent.Slug}/chat-config").GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        chatConfig.GetProperty("imageUrl").GetString().Should().Be(imageUrl);
    }

    [Fact]
    public async Task Get_ShouldReturnTheBytesWithETag_AndNotModified_WhenTheETagMatches()
    {
        var agent = await CreateAgentAsync();
        var content = Png();
        await UploadAsync(Api($"agents/{agent.AgentId}/image"), content);
        using var anonymous = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();

        var first = await anonymous.Request($"agents/{agent.Slug}/image").GetAsync();

        first.StatusCode.Should().Be(200);
        first.ResponseMessage.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        (await first.GetBytesAsync()).Should().Equal(content);
        var etag = first.ResponseMessage.Headers.ETag;
        etag.Should().NotBeNull();
        first.ResponseMessage.Headers.CacheControl!.Public.Should().BeTrue();
        first.ResponseMessage.Headers.CacheControl.MaxAge.Should().Be(TimeSpan.FromSeconds(300));

        var second = await anonymous.Request($"agents/{agent.Slug}/image")
            .WithHeader("If-None-Match", etag!.ToString())
            .GetAsync();

        second.StatusCode.Should().Be(304);

        var stale = await anonymous.Request($"agents/{agent.Slug}/image")
            .WithHeader("If-None-Match", "\"outra-versao\"")
            .GetAsync();

        stale.StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Delete_ShouldRemoveTheImage_AndTheUrlFallsBackToTheDefault()
    {
        var agent = await CreateAgentAsync();
        await UploadAsync(Api($"agents/{agent.AgentId}/image"), Png());

        var response = await Api($"agents/{agent.AgentId}/image").DeleteAsync();

        response.StatusCode.Should().Be(200);
        var info = (await Api($"agents/{agent.Slug}").GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        info.GetProperty("imageUrl").ValueKind.Should().Be(JsonValueKind.Null);
        using var anonymous = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();
        (await anonymous.Request($"agents/{agent.Slug}/image").GetAsync()).StatusCode.Should().Be(404);

        // Sem imagem, remover de novo continua 200.
        (await Api($"agents/{agent.AgentId}/image").DeleteAsync()).StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Upload_ShouldReturnBadRequest_ForARenamedPdf()
    {
        var agent = await CreateAgentAsync();
        var pdf = "%PDF-1.7 conteudo"u8.ToArray();

        var ex = await ((Func<Task<IFlurlResponse>>)(() => UploadAsync(Api($"agents/{agent.AgentId}/image"), pdf, "foto.png")))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(400);
        (await ex.Which.GetResponseJsonAsync<ApiResult<JsonElement>>()).Mensagem.Should().Be("Envie uma imagem PNG, JPG ou WebP.");
    }

    [Fact]
    public async Task Upload_ShouldReturnBadRequest_WhenTheImageIsOverTwoMegabytes()
    {
        var agent = await CreateAgentAsync();

        var ex = await ((Func<Task<IFlurlResponse>>)(() => UploadAsync(Api($"agents/{agent.AgentId}/image"), Png(2 * 1024 * 1024 + 1))))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().BeOneOf(400, 413);
    }

    [Fact]
    public async Task Upload_ShouldReturnPlanFeatureUnavailable_OnTheFreePlan()
    {
        var agent = await CreateAgentAsync("free");

        var ex = await ((Func<Task<IFlurlResponse>>)(() => UploadAsync(Api($"agents/{agent.AgentId}/image"), Png())))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(403);
        var body = await ex.Which.GetResponseJsonAsync<ApiResult<JsonElement>>();
        body.Erros.Should().Contain("plan_feature_unavailable");
        body.Mensagem.Should().Be("O plano Gratuito não permite alterar o nome nem a imagem do agente.");
    }

    [Fact]
    public async Task Get_ShouldReturnNotFound_AfterTheAgentGoesDownToTheFreePlan()
    {
        var agent = await CreateAgentAsync();
        await UploadAsync(Api($"agents/{agent.AgentId}/image"), Png());

        await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "free", billingCycle = "monthly", confirm = true });

        using var anonymous = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();
        (await anonymous.Request($"agents/{agent.Slug}/image").GetAsync()).StatusCode.Should().Be(404);
        var info = (await Api($"agents/{agent.Slug}").GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        info.GetProperty("imageUrl").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
