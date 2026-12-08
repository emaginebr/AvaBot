using Xunit;
using Moq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Controllers;
using AvaBot.API.Validators;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Controllers;

/// <summary>Imagens prontas do agente na API (feature 030, contracts/api.md, T025).</summary>
public class AgentImageControllerTest
{
    private const long AgentId = 12;
    private const long OwnerId = 7;
    private const long MemberId = 55;
    private const long StrangerId = 99;

    private static readonly AgentImagePreset Ava = AgentImagePresetCatalog.Default.Find("ava")!;
    private static readonly AgentImagePreset Bia = AgentImagePresetCatalog.Default.Find("bia")!;

    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly Mock<IAgentImageRepository<AgentImage>> _imagesMock = new();
    private readonly Agent _agent;

    public AgentImageControllerTest()
    {
        _agent = new Agent { AgentId = AgentId, OwnerUserId = OwnerId, Name = "Loja Azul", Slug = "loja-azul", PlanKey = PlanKeys.Basic, Status = 1 };
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(_agent);
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(_agent);
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, StrangerId)).ReturnsAsync((Agent?)null);
        _agentsMock.Setup(r => r.GetBySlugAsync("loja-azul")).ReturnsAsync(_agent);
    }

    private AgentImageController CreateSut(long userId = OwnerId, AgentImagePresetCatalog? catalog = null)
    {
        catalog ??= AgentImagePresetCatalog.Default;
        var service = new AgentImageService(_agentsMock.Object, _imagesMock.Object, ControllerTestHelpers.PlanPolicy(), catalog);
        return new AgentImageController(service, catalog, new AgentImagePresetSelectInfoValidator()).WithUser(userId);
    }

    private static T Body<T>(IActionResult result) => Assert.IsType<T>(Assert.IsAssignableFrom<ObjectResult>(result).Value);

    // ---------- PUT agents/{id}/image/preset ----------

    [Fact]
    public async Task SelectPreset_ShouldReturnOk_WithTheImageUrlAndTheKey()
    {
        var result = await CreateSut().SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "bia" });

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<Result<AgentImageUploadResultInfo>>(ok.Value);
        Assert.True(body.Sucesso);
        Assert.Equal("bia", body.Dados!.ImagePreset);
        Assert.Equal($"/agents/loja-azul/image?v={Bia.Sha256[..8]}", body.Dados.ImageUrl);
        _imagesMock.Verify(r => r.SelectPresetAsync(AgentId, "bia"), Times.Once);
    }

    [Fact]
    public async Task SelectPreset_ShouldReturnOkWithoutChanges_WhenTheSameKeyIsChosenAgain()
    {
        _agent.ImagePreset = "bia";

        var result = await CreateSut().SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "bia" });

        Assert.IsType<OkObjectResult>(result);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 41 caracteres
    public async Task SelectPreset_ShouldReturnBadRequest_WhenTheValidatorRefusesTheKey(string? preset)
    {
        var result = await CreateSut().SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = preset });

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        var body = Assert.IsType<Result<object>>(bad.Value);
        Assert.False(body.Sucesso);
        Assert.Equal("Imagem não encontrada.", body.Mensagem);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SelectPreset_ShouldReturnBadRequest_WhenTheBodyIsMissing()
    {
        var result = await CreateSut().SelectPreset(AgentId, null!);

        Assert.Equal("Imagem não encontrada.", Body<Result<object>>(Assert.IsType<BadRequestObjectResult>(result)).Mensagem);
    }

    [Fact]
    public async Task SelectPreset_ShouldReturnBadRequest_WhenTheKeyIsUnknown()
    {
        var result = await CreateSut().SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "nada" });

        var body = Body<Result<object>>(Assert.IsType<BadRequestObjectResult>(result));
        Assert.Equal("Imagem não encontrada.", body.Mensagem);
        Assert.Contains("Imagem não encontrada.", body.Erros!);
    }

    [Fact]
    public async Task SelectPreset_ShouldReturnBadRequest_WhenThePresetIsRetired()
    {
        var catalog = new AgentImagePresetCatalog(
        [
            new AgentImagePresetDefinition("ava", "Ava", AgentImagePresetCatalog.ResourcePrefix + "ava.jpg", Active: true, Order: 1),
            new AgentImagePresetDefinition("bia", "Bia", AgentImagePresetCatalog.ResourcePrefix + "bia.jpg", Active: false, Order: 2)
        ], typeof(AgentImagePresetCatalog).Assembly);

        var result = await CreateSut(catalog: catalog).SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "bia" });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task SelectPreset_ShouldReturnForbidden_WhenTheCallerIsNotTheOwner()
    {
        var result = await CreateSut(MemberId).SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "bia" });

        var forbidden = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, Assert.IsType<Result<object>>(forbidden.Value).Mensagem);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SelectPreset_ShouldReturnNotFound_ForAnAgentOfAnotherAccount()
    {
        var result = await CreateSut(StrangerId).SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "bia" });

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task SelectPreset_ShouldLetThePlanExceptionReachTheFilter_OnTheFreePlan()
    {
        // O PlanFeatureExceptionFilter transforma em 403 plan_feature_unavailable (feature 028).
        _agent.PlanKey = PlanKeys.Free;

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() =>
            CreateSut().SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "bia" }));

        Assert.Equal(PlanFeature.CustomBranding, ex.Feature);
    }

    [Fact]
    public async Task SelectPreset_ShouldReturnServerError_WhenTheRepositoryFails()
    {
        _imagesMock.Setup(r => r.SelectPresetAsync(AgentId, "bia")).ThrowsAsync(new InvalidOperationException("db"));

        var result = await CreateSut().SelectPreset(AgentId, new AgentImagePresetSelectInfo { Preset = "bia" });

        var error = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, error.StatusCode);
        Assert.Equal("Erro ao escolher a imagem.", Assert.IsType<Result<object>>(error.Value).Mensagem);
    }

    // ---------- DELETE agents/{id}/image ----------

    [Fact]
    public async Task Delete_ShouldReturnOk_WithoutImageNorPreset()
    {
        _agent.ImagePreset = "ava";

        var result = await CreateSut().Delete(AgentId);

        var body = Body<Result<AgentImageUploadResultInfo>>(Assert.IsType<OkObjectResult>(result));
        Assert.Null(body.Dados!.ImageUrl);
        Assert.Null(body.Dados.ImagePreset);
        _imagesMock.Verify(r => r.DeleteAsync(AgentId), Times.Once);
    }

    // ---------- GET agent-image-presets ----------

    [Fact]
    public void ListPresets_ShouldReturnTheActivePresetsInOrder_WithPreviewUrls()
    {
        var result = CreateSut().ListPresets();

        var body = Body<Result<List<AgentImagePresetInfo>>>(Assert.IsType<OkObjectResult>(result));
        Assert.True(body.Sucesso);
        Assert.Collection(body.Dados!,
            p =>
            {
                Assert.Equal("ava", p.Key);
                Assert.Equal("Ava", p.Name);
                Assert.Equal($"/agent-image-presets/ava/image?v={Ava.Sha256[..8]}", p.ImageUrl);
            },
            p =>
            {
                Assert.Equal("bia", p.Key);
                Assert.Equal("Bia", p.Name);
                Assert.Equal($"/agent-image-presets/bia/image?v={Bia.Sha256[..8]}", p.ImageUrl);
            });
    }

    [Fact]
    public void ListPresets_ShouldHideRetiredPresets()
    {
        var catalog = new AgentImagePresetCatalog(
        [
            new AgentImagePresetDefinition("ava", "Ava", AgentImagePresetCatalog.ResourcePrefix + "ava.jpg", Active: false, Order: 1),
            new AgentImagePresetDefinition("bia", "Bia", AgentImagePresetCatalog.ResourcePrefix + "bia.jpg", Active: true, Order: 2)
        ], typeof(AgentImagePresetCatalog).Assembly);

        var body = Body<Result<List<AgentImagePresetInfo>>>(CreateSut(catalog: catalog).ListPresets());

        Assert.Equal(new[] { "bia" }, body.Dados!.Select(p => p.Key));
    }

    // ---------- GET agent-image-presets/{key}/image ----------

    [Fact]
    public void GetPresetImage_ShouldReturnTheBytes_WithETagAndCache()
    {
        var sut = CreateSut();

        var result = sut.GetPresetImage("ava");

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("image/jpeg", file.ContentType);
        Assert.Equal(Ava.Content, file.FileContents);
        Assert.Equal($"\"{Ava.Sha256}\"", sut.Response.Headers.ETag.ToString());
        Assert.Equal("public, max-age=300", sut.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void GetPresetImage_ShouldIgnoreCase()
    {
        var file = Assert.IsType<FileContentResult>(CreateSut().GetPresetImage("BIA"));

        Assert.Equal(Bia.Content, file.FileContents);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetPresetImage_ShouldReturnNotModified_WhenTheETagMatches(bool weak)
    {
        var sut = CreateSut();
        sut.Request.Headers.IfNoneMatch = weak ? $"W/\"{Ava.Sha256}\"" : $"\"{Ava.Sha256}\"";

        var result = sut.GetPresetImage("ava");

        Assert.Equal(StatusCodes.Status304NotModified, Assert.IsType<StatusCodeResult>(result).StatusCode);
        Assert.Equal($"\"{Ava.Sha256}\"", sut.Response.Headers.ETag.ToString());
    }

    [Fact]
    public void GetPresetImage_ShouldReturnNotModified_ForTheWildcard()
    {
        var sut = CreateSut();
        sut.Request.Headers.IfNoneMatch = "*";

        Assert.IsType<StatusCodeResult>(sut.GetPresetImage("ava"));
    }

    [Fact]
    public void GetPresetImage_ShouldReturnTheBytes_WhenTheETagIsStale()
    {
        var sut = CreateSut();
        sut.Request.Headers.IfNoneMatch = $"\"{Bia.Sha256}\"";

        Assert.IsType<FileContentResult>(sut.GetPresetImage("ava"));
    }

    [Fact]
    public void GetPresetImage_ShouldReturnNotFound_ForAnUnknownKey()
    {
        var result = CreateSut().GetPresetImage("nada");

        Assert.Equal("Imagem não encontrada.", Body<Result<object>>(Assert.IsType<NotFoundObjectResult>(result)).Mensagem);
    }

    [Fact]
    public void GetPresetImage_ShouldServeARetiredPreset()
    {
        var catalog = new AgentImagePresetCatalog(
            [new AgentImagePresetDefinition("bia", "Bia", AgentImagePresetCatalog.ResourcePrefix + "bia.jpg", Active: false, Order: 1)],
            typeof(AgentImagePresetCatalog).Assembly);

        var file = Assert.IsType<FileContentResult>(CreateSut(catalog: catalog).GetPresetImage("bia"));

        Assert.Equal(Bia.Content, file.FileContents);
    }

    // ---------- GET agents/{slug}/image ----------

    [Fact]
    public async Task Get_ShouldServeThePresetImage_WithItsETag()
    {
        _agent.ImagePreset = "bia";
        var sut = CreateSut();

        var result = await sut.Get("loja-azul");

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("image/jpeg", file.ContentType);
        Assert.Equal(Bia.Content, file.FileContents);
        Assert.Equal($"\"{Bia.Sha256}\"", sut.Response.Headers.ETag.ToString());
        Assert.Equal("public, max-age=300", sut.Response.Headers.CacheControl.ToString());
        _imagesMock.Verify(r => r.GetAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Get_ShouldReturnNotModified_ForThePresetETag()
    {
        _agent.ImagePreset = "bia";
        var sut = CreateSut();
        sut.Request.Headers.IfNoneMatch = $"\"{Bia.Sha256}\"";

        var result = await sut.Get("loja-azul");

        Assert.Equal(StatusCodes.Status304NotModified, Assert.IsType<StatusCodeResult>(result).StatusCode);
    }

    [Fact]
    public async Task Get_ShouldReturnTheBytes_WhenTheETagIsFromTheOldOwnImage()
    {
        _agent.ImagePreset = "bia";
        var sut = CreateSut();
        sut.Request.Headers.IfNoneMatch = "\"imagem-propria-antiga\"";

        Assert.IsType<FileContentResult>(await sut.Get("loja-azul"));
    }

    [Fact]
    public async Task Get_ShouldReturnNotFound_WithAPresetOnTheFreePlan()
    {
        _agent.ImagePreset = "bia";
        _agent.PlanKey = PlanKeys.Free;

        Assert.IsType<NotFoundObjectResult>(await CreateSut().Get("loja-azul"));
    }

    [Fact]
    public async Task Get_ShouldServeTheOwnImage_WhenThereIsNoPreset()
    {
        var own = new AgentImage { AgentId = AgentId, Content = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], ContentType = "image/png", Sha256 = "abc" };
        _imagesMock.Setup(r => r.GetAsync(AgentId)).ReturnsAsync(own);
        var sut = CreateSut();

        var file = Assert.IsType<FileContentResult>(await sut.Get("loja-azul"));

        Assert.Equal("image/png", file.ContentType);
        Assert.Equal("\"abc\"", sut.Response.Headers.ETag.ToString());
    }
}
