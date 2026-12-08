using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Imagens prontas do agente (feature 030, contracts/api.md, quickstart): listar a galeria, escolher,
/// ler a imagem publica, enviar arquivo (limpa a escolha), remover e rebaixar o plano (a escolha fica).
/// </summary>
public class AgentImagePresetTest : TestBase
{
    private const string PlanErrorCode = "plan_feature_unavailable";
    private const string NotFoundMessage = "Imagem não encontrada.";
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private async Task<AgentResponse> CreateAgentAsync(string planKey = "basic")
    {
        var response = await Api("agents").PostJsonAsync(new
        {
            name = $"Pronta {Guid.NewGuid():N}"[..20],
            planKey,
            billingCycle = "monthly"
        });
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    private static byte[] Png(int size = 256)
    {
        var content = new byte[size];
        PngHeader.CopyTo(content, 0);
        Random.Shared.NextBytes(content.AsSpan(PngHeader.Length));
        return content;
    }

    private static Task<IFlurlResponse> UploadAsync(IFlurlRequest request, byte[] content)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "avatar.png");
        return request.SendAsync(HttpMethod.Put, form);
    }

    private Task<IFlurlResponse> SelectAsync(long agentId, string? preset) =>
        Api($"agents/{agentId}/image/preset").PutJsonAsync(new { preset });

    private async Task<JsonElement> AgentInfoAsync(string slug) =>
        (await Api($"agents/{slug}").GetJsonAsync<ApiResult<JsonElement>>()).Dados;

    private async Task<List<PresetResponse>> ListPresetsAsync() =>
        (await Api("agent-image-presets").GetJsonAsync<ApiResult<List<PresetResponse>>>()).Dados!;

    // ---------- Galeria ----------

    [Fact]
    public async Task ListPresets_ShouldReturnAvaAndBia_WithPreviewUrls()
    {
        var presets = await ListPresetsAsync();

        presets.Select(p => p.Key).Should().StartWith(new[] { "ava", "bia" });
        presets.Should().OnlyContain(p => p.ImageUrl.StartsWith($"/agent-image-presets/{p.Key}/image?v="));
        presets.Single(p => p.Key == "bia").Name.Should().Be("Bia");
    }

    [Fact]
    public async Task ListPresets_ShouldRequireAuthentication()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();

        (await anonymous.Request("agent-image-presets").GetAsync()).StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task PresetImage_ShouldBePublic_WithETagCacheAndNotModified()
    {
        var bia = (await ListPresetsAsync()).Single(p => p.Key == "bia");
        using var anonymous = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();

        var first = await anonymous.Request(bia.ImageUrl.TrimStart('/')).GetAsync();

        first.StatusCode.Should().Be(200);
        first.ResponseMessage.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        (await first.GetBytesAsync()).Should().NotBeEmpty();
        var etag = first.ResponseMessage.Headers.ETag;
        etag.Should().NotBeNull();
        first.ResponseMessage.Headers.CacheControl!.Public.Should().BeTrue();
        first.ResponseMessage.Headers.CacheControl.MaxAge.Should().Be(TimeSpan.FromSeconds(300));

        var second = await anonymous.Request("agent-image-presets/bia/image")
            .WithHeader("If-None-Match", etag!.ToString())
            .GetAsync();
        second.StatusCode.Should().Be(304);

        (await anonymous.Request("agent-image-presets/nada/image").GetAsync()).StatusCode.Should().Be(404);
    }

    // ---------- Fluxo do quickstart ----------

    [Fact]
    public async Task Flow_ShouldSelectServeUploadAndRemove()
    {
        var agent = await CreateAgentAsync();
        using var anonymous = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();
        var biaPreview = await anonymous.Request("agent-image-presets/bia/image").GetAsync();
        var biaBytes = await biaPreview.GetBytesAsync();

        // Escolher a Bia.
        var selected = await SelectAsync(agent.AgentId, "bia");
        selected.StatusCode.Should().Be(200);
        var result = (await selected.GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        result.GetProperty("imagePreset").GetString().Should().Be("bia");
        var imageUrl = result.GetProperty("imageUrl").GetString();
        imageUrl.Should().StartWith($"/agents/{agent.Slug}/image?v=");

        var info = await AgentInfoAsync(agent.Slug);
        info.GetProperty("imagePreset").GetString().Should().Be("bia");
        info.GetProperty("imageUrl").GetString().Should().Be(imageUrl);

        // A configuracao publica do chat usa a imagem pronta e nao expoe a chave.
        var chatConfig = (await anonymous.Request($"agents/{agent.Slug}/chat-config").GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        chatConfig.GetProperty("imageUrl").GetString().Should().Be(imageUrl);
        chatConfig.TryGetProperty("imagePreset", out _).Should().BeFalse();

        // A rota publica do agente serve os bytes da Bia, com o ETag dela.
        var publicImage = await anonymous.Request($"agents/{agent.Slug}/image").GetAsync();
        publicImage.StatusCode.Should().Be(200);
        (await publicImage.GetBytesAsync()).Should().Equal(biaBytes);
        publicImage.ResponseMessage.Headers.ETag!.Tag.Should().Be(biaPreview.ResponseMessage.Headers.ETag!.Tag);

        // Escolher a mesma de novo: 200 sem mudanca.
        var again = await SelectAsync(agent.AgentId, "bia");
        again.StatusCode.Should().Be(200);
        (await again.GetJsonAsync<ApiResult<JsonElement>>()).Dados.GetProperty("imageUrl").GetString().Should().Be(imageUrl);

        // Trocar para a Ava muda a versao da URL.
        var ava = (await (await SelectAsync(agent.AgentId, "ava")).GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        ava.GetProperty("imagePreset").GetString().Should().Be("ava");
        ava.GetProperty("imageUrl").GetString().Should().NotBe(imageUrl);

        // Enviar arquivo limpa a escolha.
        var uploaded = await UploadAsync(Api($"agents/{agent.AgentId}/image"), Png());
        var upload = (await uploaded.GetJsonAsync<ApiResult<JsonElement>>()).Dados;
        upload.GetProperty("imagePreset").ValueKind.Should().Be(JsonValueKind.Null);
        info = await AgentInfoAsync(agent.Slug);
        info.GetProperty("imagePreset").ValueKind.Should().Be(JsonValueKind.Null);
        info.GetProperty("imageUrl").GetString().Should().Be(upload.GetProperty("imageUrl").GetString());
        var ownImage = await anonymous.Request($"agents/{agent.Slug}/image").GetAsync();
        ownImage.ResponseMessage.Content.Headers.ContentType!.MediaType.Should().Be("image/png");

        // Escolher a Bia descarta a imagem propria.
        await SelectAsync(agent.AgentId, "bia");
        (await anonymous.Request($"agents/{agent.Slug}/image").GetBytesAsync()).Should().Equal(biaBytes);

        // Remover volta a imagem padrao.
        (await Api($"agents/{agent.AgentId}/image").DeleteAsync()).StatusCode.Should().Be(200);
        info = await AgentInfoAsync(agent.Slug);
        info.GetProperty("imagePreset").ValueKind.Should().Be(JsonValueKind.Null);
        info.GetProperty("imageUrl").ValueKind.Should().Be(JsonValueKind.Null);
        (await anonymous.Request($"agents/{agent.Slug}/image").GetAsync()).StatusCode.Should().Be(404);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nada")]
    public async Task Select_ShouldReturnBadRequest_ForAnEmptyOrUnknownKey(string preset)
    {
        var agent = await CreateAgentAsync();

        var ex = await ((Func<Task<IFlurlResponse>>)(() => SelectAsync(agent.AgentId, preset)))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(400);
        (await ex.Which.GetResponseJsonAsync<ApiResult<JsonElement>>()).Mensagem.Should().Be(NotFoundMessage);
    }

    [Fact]
    public async Task Select_ShouldReturnNotFound_ForAnUnknownAgent()
    {
        var ex = await ((Func<Task<IFlurlResponse>>)(() => SelectAsync(long.MaxValue, "bia")))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Select_ShouldReturnPlanFeatureUnavailable_OnTheFreePlan()
    {
        var agent = await CreateAgentAsync("free");

        var ex = await ((Func<Task<IFlurlResponse>>)(() => SelectAsync(agent.AgentId, "bia")))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(403);
        var body = await ex.Which.GetResponseJsonAsync<ApiResult<JsonElement>>();
        body.Erros.Should().Contain(PlanErrorCode);
    }

    [Fact]
    public async Task Downgrade_ShouldHideThePreset_AndUpgradeShouldBringItBack()
    {
        var agent = await CreateAgentAsync();
        await SelectAsync(agent.AgentId, "bia");
        using var anonymous = new FlurlClient(Settings.BaseUrl).AllowAnyHttpStatus();

        await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "free", billingCycle = "monthly", confirm = true });

        (await anonymous.Request($"agents/{agent.Slug}/image").GetAsync()).StatusCode.Should().Be(404);
        var info = await AgentInfoAsync(agent.Slug);
        info.GetProperty("imageUrl").ValueKind.Should().Be(JsonValueKind.Null);
        info.GetProperty("imagePreset").GetString().Should().Be("bia");

        await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "basic", billingCycle = "monthly", confirm = true });

        (await anonymous.Request($"agents/{agent.Slug}/image").GetAsync()).StatusCode.Should().Be(200);
        (await AgentInfoAsync(agent.Slug)).GetProperty("imagePreset").GetString().Should().Be("bia");
    }

    private sealed class PresetResponse
    {
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
    }
}
