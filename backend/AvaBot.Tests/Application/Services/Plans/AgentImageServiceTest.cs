using System.Security.Cryptography;
using Xunit;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.Application.Services.Plans;

public class AgentImageServiceTest
{
    private const long AgentId = 12;
    private const long OwnerId = 7;
    private const long MemberId = 55;

    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly Mock<IAgentImageRepository<AgentImage>> _imagesMock = new();
    private readonly AgentImageService _sut;

    public AgentImageServiceTest()
    {
        _sut = new AgentImageService(_agentsMock.Object, _imagesMock.Object, ControllerTestHelpers.PlanPolicy(), AgentImagePresetCatalog.Default);
        _imagesMock.Setup(r => r.UpsertAsync(It.IsAny<AgentImage>())).ReturnsAsync((AgentImage i) => i);
    }

    private Agent ArrangeAgent(string planKey = PlanKeys.Basic, int status = 1)
    {
        var agent = new Agent { AgentId = AgentId, OwnerUserId = OwnerId, Name = "Loja Azul", Slug = "loja-azul", PlanKey = planKey, Status = status };
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(agent);
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(agent);
        _agentsMock.Setup(r => r.GetBySlugAsync("loja-azul")).ReturnsAsync(agent);
        return agent;
    }

    private static byte[] WithHeader(byte[] header, int size = 64)
    {
        var content = new byte[Math.Max(size, header.Length)];
        header.CopyTo(content, 0);
        return content;
    }

    private static byte[] Png(int size = 64) => WithHeader([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], size);
    private static byte[] Jpeg(int size = 64) => WithHeader([0xFF, 0xD8, 0xFF, 0xE0], size);
    private static byte[] Webp(int size = 64) => WithHeader("RIFF\0\0\0\0WEBPVP8 "u8.ToArray(), size);
    private static byte[] Pdf() => WithHeader("%PDF-1.7"u8.ToArray());

    // ---------- Tipos pelos bytes ----------

    public static TheoryData<string, string> ValidImages() => new()
    {
        { "png", "image/png" },
        { "jpeg", "image/jpeg" },
        { "webp", "image/webp" }
    };

    private static byte[] Sample(string kind) => kind switch
    {
        "png" => Png(),
        "jpeg" => Jpeg(),
        "webp" => Webp(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    [Theory]
    [MemberData(nameof(ValidImages))]
    public async Task UploadAsync_ShouldStoreTheImage_WithTheTypeDetectedFromTheBytes(string kind, string contentType)
    {
        ArrangeAgent();
        AgentImage? stored = null;
        _imagesMock.Setup(r => r.UpsertAsync(It.IsAny<AgentImage>())).Callback<AgentImage>(i => stored = i).ReturnsAsync((AgentImage i) => i);
        var content = Sample(kind);
        var sha = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

        var url = await _sut.UploadAsync(AgentId, OwnerId, content);

        Assert.NotNull(stored);
        Assert.Equal(contentType, stored!.ContentType);
        Assert.Equal(AgentId, stored.AgentId);
        Assert.Equal(content.Length, stored.SizeBytes);
        Assert.Equal(sha, stored.Sha256);
        Assert.Equal($"/agents/loja-azul/image?v={sha[..8]}", url);
    }

    [Fact]
    public async Task UploadAsync_ShouldRefuseARenamedPdf()
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _sut.UploadAsync(AgentId, OwnerId, Pdf()));

        Assert.Equal("Envie uma imagem PNG, JPG ou WebP.", ex.Message);
        _imagesMock.Verify(r => r.UpsertAsync(It.IsAny<AgentImage>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task UploadAsync_ShouldRefuseEmptyOrTruncatedFiles(int size)
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _sut.UploadAsync(AgentId, OwnerId, new byte[size]));

        Assert.Equal(AgentImageService.InvalidTypeMessage, ex.Message);
    }

    [Fact]
    public void DetectContentType_ShouldRefuseRiffFilesThatAreNotWebp()
    {
        Assert.Null(AgentImageService.DetectContentType(WithHeader("RIFF\0\0\0\0WAVEfmt "u8.ToArray())));
        Assert.Null(AgentImageService.DetectContentType(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));
    }

    // ---------- Limite de 2 MB ----------

    [Fact]
    public async Task UploadAsync_ShouldAcceptExactlyTwoMegabytes()
    {
        ArrangeAgent();

        await _sut.UploadAsync(AgentId, OwnerId, Png(AgentImage.MaxSizeBytes));

        _imagesMock.Verify(r => r.UpsertAsync(It.Is<AgentImage>(i => i.SizeBytes == AgentImage.MaxSizeBytes)), Times.Once);
    }

    [Fact]
    public async Task UploadAsync_ShouldRefuseImagesOverTwoMegabytes()
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _sut.UploadAsync(AgentId, OwnerId, Png(AgentImage.MaxSizeBytes + 1)));

        Assert.Equal("A imagem deve ter até 2 MB.", ex.Message);
        _imagesMock.Verify(r => r.UpsertAsync(It.IsAny<AgentImage>()), Times.Never);
    }

    // ---------- Plano e dono ----------

    [Fact]
    public async Task UploadAsync_ShouldRefuseWithTheFreeMessage_WhenThePlanIsFree()
    {
        ArrangeAgent(PlanKeys.Free);

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.UploadAsync(AgentId, OwnerId, Png()));

        Assert.Equal(PlanFeature.CustomBranding, ex.Feature);
        Assert.Equal("O plano Gratuito não permite alterar o nome nem a imagem do agente.", ex.Message);
        _imagesMock.Verify(r => r.UpsertAsync(It.IsAny<AgentImage>()), Times.Never);
    }

    [Fact]
    public async Task UploadAsync_ShouldRefuse_WhenTheCallerIsNotTheOwner()
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.UploadAsync(AgentId, MemberId, Png()));

        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, ex.Message);
        _imagesMock.Verify(r => r.UpsertAsync(It.IsAny<AgentImage>()), Times.Never);
    }

    [Fact]
    public async Task UploadAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, 99)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.UploadAsync(AgentId, 99, Png()));
    }

    [Fact]
    public async Task DeleteAsync_ShouldRemoveTheImage_ForTheOwner()
    {
        ArrangeAgent();

        await _sut.DeleteAsync(AgentId, OwnerId);

        _imagesMock.Verify(r => r.DeleteAsync(AgentId), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ShouldWork_EvenOnTheFreePlan()
    {
        // Voltar a imagem padrao nao depende do plano (contracts/api.md: "Dono").
        ArrangeAgent(PlanKeys.Free);

        await _sut.DeleteAsync(AgentId, OwnerId);

        _imagesMock.Verify(r => r.DeleteAsync(AgentId), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ShouldRefuse_WhenTheCallerIsNotTheOwner()
    {
        ArrangeAgent();

        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.DeleteAsync(AgentId, MemberId));

        _imagesMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    // ---------- Leitura publica ----------

    [Fact]
    public async Task GetPublicAsync_ShouldReturnTheImage_WhenThePlanHasCustomBranding()
    {
        ArrangeAgent();
        var image = new AgentImage { AgentId = AgentId, Content = Png(), ContentType = "image/png", Sha256 = "abc" };
        _imagesMock.Setup(r => r.GetAsync(AgentId)).ReturnsAsync(image);

        var result = await _sut.GetPublicAsync("loja-azul");

        Assert.NotNull(result);
        Assert.Same(image.Content, result!.Content);
        Assert.Equal(image.ContentType, result.ContentType);
        Assert.Equal(image.Sha256, result.Sha256);
    }

    [Fact]
    public async Task GetPublicAsync_ShouldReturnNull_WhenThePlanIsFree()
    {
        ArrangeAgent(PlanKeys.Free);
        _imagesMock.Setup(r => r.GetAsync(AgentId)).ReturnsAsync(new AgentImage { AgentId = AgentId });

        Assert.Null(await _sut.GetPublicAsync("loja-azul"));
        _imagesMock.Verify(r => r.GetAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task GetPublicAsync_ShouldReturnNull_WhenTheAgentIsSuspended()
    {
        ArrangeAgent(status: 0);
        _imagesMock.Setup(r => r.GetAsync(AgentId)).ReturnsAsync(new AgentImage { AgentId = AgentId });

        Assert.Null(await _sut.GetPublicAsync("loja-azul"));
    }

    [Fact]
    public async Task GetPublicAsync_ShouldReturnNull_WhenTheSlugDoesNotExist()
    {
        _agentsMock.Setup(r => r.GetBySlugAsync("nada")).ReturnsAsync((Agent?)null);

        Assert.Null(await _sut.GetPublicAsync("nada"));
    }

    // ---------- imageUrl ----------

    [Fact]
    public async Task GetImageUrlAsync_ShouldUseTheHashPrefixAsVersion()
    {
        var agent = ArrangeAgent();
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync("0123456789abcdef");

        Assert.Equal("/agents/loja-azul/image?v=01234567", await _sut.GetImageUrlAsync(agent));
    }

    [Fact]
    public async Task GetImageUrlAsync_ShouldBeNull_WithoutImageOrOnTheFreePlan()
    {
        var agent = ArrangeAgent();
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync((string?)null);
        Assert.Null(await _sut.GetImageUrlAsync(agent));

        agent.PlanKey = PlanKeys.Free;
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync("0123456789abcdef");
        Assert.Null(await _sut.GetImageUrlAsync(agent));
    }

    [Fact]
    public async Task GetImageUrlsAsync_ShouldOnlyFillBrandedAgentsWithImage()
    {
        var branded = new Agent { AgentId = 1, Slug = "a", PlanKey = PlanKeys.Basic };
        var free = new Agent { AgentId = 2, Slug = "b", PlanKey = PlanKeys.Free };
        var noImage = new Agent { AgentId = 3, Slug = "c", PlanKey = PlanKeys.Max };
        _imagesMock.Setup(r => r.GetHashesAsync(It.IsAny<IEnumerable<long>>()))
            .ReturnsAsync(new Dictionary<long, string> { [1] = "aaaaaaaaaaaa", [2] = "bbbbbbbbbbbb" });

        var urls = await _sut.GetImageUrlsAsync([branded, free, noImage]);

        Assert.Equal("/agents/a/image?v=aaaaaaaa", urls[1]);
        Assert.Null(urls[2]);
        Assert.Null(urls[3]);
        _imagesMock.Verify(r => r.GetHashesAsync(It.Is<IEnumerable<long>>(ids => !ids.Contains(2L))), Times.Once);
    }

    [Fact]
    public void BuildImageUrl_ShouldEscapeTheSlug()
    {
        Assert.Equal("/agents/a%20b/image?v=abc", AgentImageService.BuildImageUrl("a b", "abc"));
    }

    // ================= Feature 030: imagens prontas =================

    private static readonly AgentImagePreset Ava = AgentImagePresetCatalog.Default.Find("ava")!;
    private static readonly AgentImagePreset Bia = AgentImagePresetCatalog.Default.Find("bia")!;

    /// <summary>Catalogo com a Ava ativa e a Bia retirada (Active = false), sobre os recursos reais.</summary>
    private static AgentImagePresetCatalog CatalogWithRetiredBia() => new(
    [
        new AgentImagePresetDefinition("ava", "Ava", AgentImagePresetCatalog.ResourcePrefix + "ava.jpg", Active: true, Order: 1),
        new AgentImagePresetDefinition("bia", "Bia", AgentImagePresetCatalog.ResourcePrefix + "bia.jpg", Active: false, Order: 2)
    ], typeof(AgentImagePresetCatalog).Assembly);

    private AgentImageService ServiceWith(AgentImagePresetCatalog catalog) =>
        new(_agentsMock.Object, _imagesMock.Object, ControllerTestHelpers.PlanPolicy(), catalog);

    // ---------- SelectPresetAsync ----------

    [Fact]
    public async Task SelectPresetAsync_ShouldDiscardTheOwnImage_AndStoreTheKey()
    {
        var agent = ArrangeAgent();

        var result = await _sut.SelectPresetAsync(AgentId, OwnerId, "bia");

        Assert.Equal("bia", result.ImagePreset);
        Assert.Equal($"/agents/loja-azul/image?v={Bia.Sha256[..8]}", result.ImageUrl);
        Assert.Equal("bia", agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(AgentId, "bia"), Times.Once);
        _imagesMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
        _imagesMock.Verify(r => r.UpsertAsync(It.IsAny<AgentImage>()), Times.Never);
    }

    [Theory]
    [InlineData("BIA")]
    [InlineData(" Bia ")]
    public async Task SelectPresetAsync_ShouldStoreTheCanonicalKey_IgnoringCaseAndSpaces(string preset)
    {
        var agent = ArrangeAgent();

        var result = await _sut.SelectPresetAsync(AgentId, OwnerId, preset);

        Assert.Equal("bia", result.ImagePreset);
        Assert.Equal("bia", agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(AgentId, "bia"), Times.Once);
    }

    [Fact]
    public async Task SelectPresetAsync_ShouldChangeNothing_WhenTheSameKeyIsAlreadyInUse()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "ava";

        var result = await _sut.SelectPresetAsync(AgentId, OwnerId, "ava");

        Assert.Equal("ava", result.ImagePreset);
        Assert.Equal($"/agents/loja-azul/image?v={Ava.Sha256[..8]}", result.ImageUrl);
        Assert.Equal("ava", agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
        _imagesMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task SelectPresetAsync_ShouldSwitchFromOnePresetToAnother()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "ava";

        await _sut.SelectPresetAsync(AgentId, OwnerId, "bia");

        Assert.Equal("bia", agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(AgentId, "bia"), Times.Once);
    }

    [Fact]
    public async Task SelectPresetAsync_ShouldRefuse_WhenTheCallerIsNotTheOwner()
    {
        var agent = ArrangeAgent();

        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.SelectPresetAsync(AgentId, MemberId, "bia"));

        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, ex.Message);
        Assert.Null(agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SelectPresetAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, 99)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.SelectPresetAsync(AgentId, 99, "bia"));

        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SelectPresetAsync_ShouldRefuseWithTheFreeMessage_WhenThePlanIsFree()
    {
        var agent = ArrangeAgent(PlanKeys.Free);

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.SelectPresetAsync(AgentId, OwnerId, "bia"));

        Assert.Equal(PlanFeature.CustomBranding, ex.Feature);
        Assert.Equal("O plano Gratuito não permite alterar o nome nem a imagem do agente.", ex.Message);
        Assert.Null(agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SelectPresetAsync_ShouldCheckThePlanBeforeTheKey()
    {
        ArrangeAgent(PlanKeys.Free);

        await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.SelectPresetAsync(AgentId, OwnerId, "nada"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nada")]
    [InlineData("ava.jpg")]
    public async Task SelectPresetAsync_ShouldRefuse_WhenTheKeyIsEmptyOrUnknown(string? preset)
    {
        var agent = ArrangeAgent();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _sut.SelectPresetAsync(AgentId, OwnerId, preset));

        Assert.Equal("Imagem não encontrada.", ex.Message);
        Assert.Null(agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SelectPresetAsync_ShouldRefuse_WhenThePresetIsRetired()
    {
        var agent = ArrangeAgent();
        var sut = ServiceWith(CatalogWithRetiredBia());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => sut.SelectPresetAsync(AgentId, OwnerId, "bia"));

        Assert.Equal(AgentImageService.PresetNotFoundMessage, ex.Message);
        Assert.Null(agent.ImagePreset);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    // ---------- Envio e remocao limpam a escolha ----------

    [Fact]
    public async Task UploadAsync_ShouldClearThePresetChoice()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "ava";
        var content = Png();
        var sha = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

        var url = await _sut.UploadAsync(AgentId, OwnerId, content);

        Assert.Null(agent.ImagePreset);
        Assert.Equal($"/agents/loja-azul/image?v={sha[..8]}", url);
        // A limpeza de image_preset acontece no repositorio, na mesma transacao do upsert.
        _imagesMock.Verify(r => r.UpsertAsync(It.Is<AgentImage>(i => i.AgentId == AgentId && i.Sha256 == sha)), Times.Once);
        _imagesMock.Verify(r => r.SelectPresetAsync(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_ShouldClearTheOwnImageAndThePresetChoice()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "bia";

        await _sut.DeleteAsync(AgentId, OwnerId);

        Assert.Null(agent.ImagePreset);
        _imagesMock.Verify(r => r.DeleteAsync(AgentId), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ShouldClearThePresetChoice_EvenOnTheFreePlan()
    {
        var agent = ArrangeAgent(PlanKeys.Free);
        agent.ImagePreset = "bia";

        await _sut.DeleteAsync(AgentId, OwnerId);

        Assert.Null(agent.ImagePreset);
        _imagesMock.Verify(r => r.DeleteAsync(AgentId), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ShouldRefuseANonOwner_WithAPresetChosen()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "bia";

        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.DeleteAsync(AgentId, MemberId));

        Assert.Equal("bia", agent.ImagePreset);
        _imagesMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    // ---------- imageUrl com imagem pronta ----------

    [Fact]
    public async Task GetImageUrlAsync_ShouldUseThePreset_WithoutQueryingTheOwnImage()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "bia";
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync("0123456789abcdef");

        var url = await _sut.GetImageUrlAsync(agent);

        Assert.Equal($"/agents/loja-azul/image?v={Bia.Sha256[..8]}", url);
        _imagesMock.Verify(r => r.GetHashAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task GetImageUrlAsync_ShouldBeNull_WithAPresetOnTheFreePlan()
    {
        var agent = ArrangeAgent(PlanKeys.Free);
        agent.ImagePreset = "bia";

        Assert.Null(await _sut.GetImageUrlAsync(agent));
        Assert.Equal("bia", agent.ImagePreset);
    }

    [Fact]
    public async Task GetImageUrlAsync_ShouldFallBackToTheOwnImage_WhenThePresetKeyIsOrphan()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "removida";
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync("0123456789abcdef");

        Assert.Equal("/agents/loja-azul/image?v=01234567", await _sut.GetImageUrlAsync(agent));
    }

    [Fact]
    public async Task GetImageUrlAsync_ShouldBeNull_WhenThePresetKeyIsOrphanAndThereIsNoOwnImage()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "removida";
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync((string?)null);

        Assert.Null(await _sut.GetImageUrlAsync(agent));
    }

    [Fact]
    public async Task GetImageUrlAsync_ShouldStillServeARetiredPreset_ToWhoAlreadyChoseIt()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "bia";
        var sut = ServiceWith(CatalogWithRetiredBia());

        Assert.Equal($"/agents/loja-azul/image?v={Bia.Sha256[..8]}", await sut.GetImageUrlAsync(agent));
    }

    [Fact]
    public async Task GetImageUrlsAsync_ShouldUsePresets_AndOnlyQueryHashesForTheOthers()
    {
        var withPreset = new Agent { AgentId = 1, Slug = "a", PlanKey = PlanKeys.Basic, ImagePreset = "ava" };
        var withOwn = new Agent { AgentId = 2, Slug = "b", PlanKey = PlanKeys.Pro };
        var freeWithPreset = new Agent { AgentId = 3, Slug = "c", PlanKey = PlanKeys.Free, ImagePreset = "bia" };
        var orphan = new Agent { AgentId = 4, Slug = "d", PlanKey = PlanKeys.Max, ImagePreset = "removida" };
        var orphanWithoutImage = new Agent { AgentId = 5, Slug = "e", PlanKey = PlanKeys.Max, ImagePreset = "removida" };
        IEnumerable<long>? queried = null;
        _imagesMock.Setup(r => r.GetHashesAsync(It.IsAny<IEnumerable<long>>()))
            .Callback<IEnumerable<long>>(ids => queried = ids.ToList())
            .ReturnsAsync(new Dictionary<long, string> { [2] = "bbbbbbbbbbbb", [4] = "dddddddddddd" });

        var urls = await _sut.GetImageUrlsAsync([withPreset, withOwn, freeWithPreset, orphan, orphanWithoutImage]);

        Assert.Equal($"/agents/a/image?v={Ava.Sha256[..8]}", urls[1]);
        Assert.Equal("/agents/b/image?v=bbbbbbbb", urls[2]);
        Assert.Null(urls[3]);
        Assert.Equal("/agents/d/image?v=dddddddd", urls[4]);
        Assert.Null(urls[5]);
        Assert.NotNull(queried);
        Assert.Equal(new long[] { 2, 4, 5 }, queried!.OrderBy(id => id));
    }

    // ---------- Leitura publica com imagem pronta ----------

    [Fact]
    public async Task GetPublicAsync_ShouldReturnThePresetImage_WithoutReadingTheOwnImage()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "bia";

        var result = await _sut.GetPublicAsync("loja-azul");

        Assert.NotNull(result);
        Assert.Same(Bia.Content, result!.Content);
        Assert.Equal("image/jpeg", result.ContentType);
        Assert.Equal(Bia.Sha256, result.Sha256);
        _imagesMock.Verify(r => r.GetAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task GetPublicAsync_ShouldPreferThePreset_OverAStrayOwnImage()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "ava";
        _imagesMock.Setup(r => r.GetAsync(AgentId))
            .ReturnsAsync(new AgentImage { AgentId = AgentId, Content = Png(), ContentType = "image/png", Sha256 = "abc" });

        var result = await _sut.GetPublicAsync("loja-azul");

        Assert.Equal(Ava.Sha256, result!.Sha256);
    }

    [Fact]
    public async Task GetPublicAsync_ShouldReturnNull_WithAPresetOnTheFreePlan()
    {
        var agent = ArrangeAgent(PlanKeys.Free);
        agent.ImagePreset = "bia";

        Assert.Null(await _sut.GetPublicAsync("loja-azul"));
    }

    [Fact]
    public async Task GetPublicAsync_ShouldReturnNull_WithAPresetOnASuspendedAgent()
    {
        var agent = ArrangeAgent(status: 0);
        agent.ImagePreset = "bia";

        Assert.Null(await _sut.GetPublicAsync("loja-azul"));
    }

    [Fact]
    public async Task GetPublicAsync_ShouldFallBackToTheOwnImage_WhenThePresetKeyIsOrphan()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "removida";
        var image = new AgentImage { AgentId = AgentId, Content = Png(), ContentType = "image/png", Sha256 = "abc" };
        _imagesMock.Setup(r => r.GetAsync(AgentId)).ReturnsAsync(image);

        var result = await _sut.GetPublicAsync("loja-azul");

        Assert.Equal("abc", result!.Sha256);
    }

    [Fact]
    public async Task GetPublicAsync_ShouldServeARetiredPreset()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "bia";

        var result = await ServiceWith(CatalogWithRetiredBia()).GetPublicAsync("loja-azul");

        Assert.Equal(Bia.Sha256, result!.Sha256);
    }

    // ---------- Rebaixamento ----------

    [Fact]
    public async Task Downgrade_ShouldKeepTheStoredKey_AndTheImageComesBackOnUpgrade()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "bia";

        agent.PlanKey = PlanKeys.Free;
        Assert.Null(await _sut.GetImageUrlAsync(agent));
        Assert.Null(await _sut.GetPublicAsync("loja-azul"));
        Assert.Equal("bia", agent.ImagePreset);

        agent.PlanKey = PlanKeys.Basic;
        Assert.Equal($"/agents/loja-azul/image?v={Bia.Sha256[..8]}", await _sut.GetImageUrlAsync(agent));
    }

    // ---------- ApplyAsync ----------

    [Fact]
    public async Task ApplyAsync_ShouldFillTheImagePresetAndTheEffectiveImageUrl()
    {
        var agent = ArrangeAgent();
        agent.ImagePreset = "ava";
        var info = new AgentInfo();

        await _sut.ApplyAsync(info, agent);

        Assert.Equal("ava", info.ImagePreset);
        Assert.Equal($"/agents/loja-azul/image?v={Ava.Sha256[..8]}", info.ImageUrl);
    }

    [Fact]
    public async Task ApplyAsync_ShouldKeepTheImagePreset_ButNullTheUrl_OnTheFreePlan()
    {
        var agent = ArrangeAgent(PlanKeys.Free);
        agent.ImagePreset = "ava";
        var info = new AgentInfo();

        await _sut.ApplyAsync(info, agent);

        Assert.Equal("ava", info.ImagePreset);
        Assert.Null(info.ImageUrl);
    }
}
