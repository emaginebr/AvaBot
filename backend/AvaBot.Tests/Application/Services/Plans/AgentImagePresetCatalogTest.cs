using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Xunit;
using AvaBot.Application.Services.Plans;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>Catalogo das imagens prontas (feature 030, research R2, T023).</summary>
public class AgentImagePresetCatalogTest
{
    private const string AvaResource = AgentImagePresetCatalog.ResourcePrefix + "ava.png";
    private const string BiaResource = AgentImagePresetCatalog.ResourcePrefix + "bia.png";
    private static readonly Assembly ApplicationAssembly = typeof(AgentImagePresetCatalog).Assembly;

    /// <summary>Catalogo de teste: "bia" antes de "ava" e uma personagem retirada ("antiga"), todas com recursos reais.</summary>
    private static AgentImagePresetCatalog CatalogWithInactive() => new(
    [
        new AgentImagePresetDefinition("ava", "Ava", AvaResource, Active: true, Order: 2),
        new AgentImagePresetDefinition("antiga", "Antiga", BiaResource, Active: false, Order: 0),
        new AgentImagePresetDefinition("bia", "Bia", BiaResource, Active: true, Order: 1)
    ], ApplicationAssembly);

    // ---------- Recursos reais ----------

    [Theory]
    [InlineData("ava", "Ava", 1)]
    [InlineData("bia", "Bia", 2)]
    public void Default_ShouldLoadTheEmbeddedPngs_WithTheirSha256(string key, string name, int order)
    {
        var preset = AgentImagePresetCatalog.Default.Find(key);

        Assert.NotNull(preset);
        Assert.Equal(key, preset!.Key);
        Assert.Equal(name, preset.Name);
        Assert.Equal(order, preset.Order);
        Assert.True(preset.Active);
        Assert.Equal("image/png", preset.ContentType);
        Assert.True(preset.Content.Length > 3);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, preset.Content[..4]);
        Assert.Matches("^[0-9a-f]{64}$", preset.Sha256);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(preset.Content)).ToLowerInvariant(), preset.Sha256);
    }

    [Fact]
    public void Default_ShouldListThePresetsInGalleryOrder()
    {
        Assert.Equal(new[] { "ava", "bia", "lia", "zoe", "leo", "kai", "davi", "gui" }, AgentImagePresetCatalog.Default.ListActive().Select(p => p.Key));
    }

    [Fact]
    public void Default_ShouldBeTheSameInstance()
    {
        Assert.Same(AgentImagePresetCatalog.Default, AgentImagePresetCatalog.Default);
    }

    [Fact]
    public void Default_ShouldHaveDifferentImagesForEachPreset()
    {
        var hashes = AgentImagePresetCatalog.Default.All.Select(p => p.Sha256).ToList();

        Assert.Equal(hashes.Count, hashes.Distinct().Count());
    }

    // ---------- ListActive ----------

    [Fact]
    public void ListActive_ShouldFollowTheOrder_AndSkipInactivePresets()
    {
        var catalog = CatalogWithInactive();

        Assert.Equal(new[] { "bia", "ava" }, catalog.ListActive().Select(p => p.Key));
        Assert.Equal(3, catalog.All.Count);
    }

    [Fact]
    public void ListActive_ShouldBreakTiesByKey()
    {
        var catalog = new AgentImagePresetCatalog(
        [
            new AgentImagePresetDefinition("bia", "Bia", BiaResource, Active: true, Order: 1),
            new AgentImagePresetDefinition("ava", "Ava", AvaResource, Active: true, Order: 1)
        ], ApplicationAssembly);

        Assert.Equal(new[] { "ava", "bia" }, catalog.ListActive().Select(p => p.Key));
    }

    [Fact]
    public void ListActive_ShouldBeEmpty_WhenEveryPresetIsInactive()
    {
        var catalog = new AgentImagePresetCatalog(
            [new AgentImagePresetDefinition("ava", "Ava", AvaResource, Active: false, Order: 1)], ApplicationAssembly);

        Assert.Empty(catalog.ListActive());
        Assert.NotNull(catalog.Find("ava"));
    }

    // ---------- Find ----------

    [Fact]
    public void Find_ShouldReturnInactivePresets()
    {
        var preset = CatalogWithInactive().Find("antiga");

        Assert.NotNull(preset);
        Assert.False(preset!.Active);
        Assert.Equal("Antiga", preset.Name);
        Assert.Equal(AgentImagePresetCatalog.Default.Find("bia")!.Sha256, preset.Sha256);
    }

    [Theory]
    [InlineData("BIA")]
    [InlineData("Bia")]
    [InlineData(" bia ")]
    public void Find_ShouldIgnoreCaseAndSurroundingSpaces(string key)
    {
        var preset = AgentImagePresetCatalog.Default.Find(key);

        Assert.NotNull(preset);
        Assert.Equal("bia", preset!.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nada")]
    [InlineData("av")]
    public void Find_ShouldReturnNull_ForEmptyOrUnknownKeys(string? key)
    {
        Assert.Null(AgentImagePresetCatalog.Default.Find(key));
    }

    // ---------- BuildPreviewUrl ----------

    [Fact]
    public void BuildPreviewUrl_ShouldFollowTheContract()
    {
        var preset = AgentImagePresetCatalog.Default.Find("ava")!;

        var url = AgentImagePresetCatalog.BuildPreviewUrl(preset);

        Assert.Equal($"/agent-image-presets/ava/image?v={preset.Sha256[..8]}", url);
        Assert.Matches(new Regex("^/agent-image-presets/ava/image\\?v=[0-9a-f]{8}$"), url);
    }

    [Fact]
    public void BuildPreviewUrl_ShouldUseTheWholeHash_WhenItIsShorterThanTheVersion()
    {
        var preset = new AgentImagePreset("x-y", "X", "image/jpeg", [0xFF, 0xD8, 0xFF], "abc", true, 1);

        Assert.Equal("/agent-image-presets/x-y/image?v=abc", AgentImagePresetCatalog.BuildPreviewUrl(preset));
    }

    // ---------- Falhas na construcao ----------

    [Fact]
    public void Constructor_ShouldFail_WhenTheResourceIsMissing()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new AgentImagePresetCatalog(
            [new AgentImagePresetDefinition("cleo", "Cleo", AgentImagePresetCatalog.ResourcePrefix + "cleo.jpg", true, 3)],
            ApplicationAssembly));

        Assert.Contains("cleo", ex.Message);
    }

    [Fact]
    public void Constructor_ShouldFail_WhenTheResourceIsNotAnImage()
    {
        // Recurso embutido real do mesmo assembly, mas texto (Markdown).
        var ex = Assert.Throws<InvalidOperationException>(() => new AgentImagePresetCatalog(
            [new AgentImagePresetDefinition("prompt", "Prompt", "Prompts/DefaultSystemPrompt.md", true, 1)],
            ApplicationAssembly));

        Assert.Contains("Prompts/DefaultSystemPrompt.md", ex.Message);
    }

    [Fact]
    public void Constructor_ShouldFail_WhenTheResourceIsInAnotherAssembly()
    {
        Assert.Throws<InvalidOperationException>(() => new AgentImagePresetCatalog(
            [new AgentImagePresetDefinition("ava", "Ava", AvaResource, true, 1)],
            typeof(AgentImagePresetCatalogTest).Assembly));
    }

    [Fact]
    public void Constructor_ShouldFail_WhenAKeyIsRepeated()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new AgentImagePresetCatalog(
        [
            new AgentImagePresetDefinition("ava", "Ava", AvaResource, true, 1),
            new AgentImagePresetDefinition("ava", "Ava 2", BiaResource, false, 2)
        ], ApplicationAssembly));

        Assert.Contains("ava", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ava")]
    [InlineData("a b")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 41
    public void Constructor_ShouldFail_WhenTheKeyIsInvalid(string key)
    {
        Assert.Throws<InvalidOperationException>(() => new AgentImagePresetCatalog(
            [new AgentImagePresetDefinition(key, "Ava", AvaResource, true, 1)], ApplicationAssembly));
    }

    [Fact]
    public void Constructor_ShouldAcceptAKeyWithExactly40Characters()
    {
        var key = new string('a', AgentImagePresetCatalog.KeyMaxLength);

        var catalog = new AgentImagePresetCatalog([new AgentImagePresetDefinition(key, "Ava", AvaResource, true, 1)], ApplicationAssembly);

        Assert.NotNull(catalog.Find(key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_ShouldFail_WhenTheNameIsEmpty(string name)
    {
        Assert.Throws<InvalidOperationException>(() => new AgentImagePresetCatalog(
            [new AgentImagePresetDefinition("ava", name, AvaResource, true, 1)], ApplicationAssembly));
    }

    [Fact]
    public void Constructor_ShouldRejectNullArguments()
    {
        Assert.Throws<ArgumentNullException>(() => new AgentImagePresetCatalog(null!, ApplicationAssembly));
        Assert.Throws<ArgumentNullException>(() => new AgentImagePresetCatalog([], null!));
    }

    [Fact]
    public void Constructor_ShouldAcceptAnEmptyList()
    {
        var catalog = new AgentImagePresetCatalog([], ApplicationAssembly);

        Assert.Empty(catalog.ListActive());
        Assert.Empty(catalog.All);
        Assert.Null(catalog.Find("ava"));
    }
}
