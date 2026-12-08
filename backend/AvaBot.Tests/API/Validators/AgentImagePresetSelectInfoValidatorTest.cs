using Xunit;
using AvaBot.API.Validators;
using AvaBot.DTO;

namespace AvaBot.Tests.API.Validators;

/// <summary>Escolha de imagem pronta (feature 030): chave obrigatoria, ate 40 caracteres.</summary>
public class AgentImagePresetSelectInfoValidatorTest
{
    private readonly AgentImagePresetSelectInfoValidator _sut = new();

    [Theory]
    [InlineData("ava")]
    [InlineData("BIA")]
    [InlineData("desconhecida")] // existencia e conferida no servico
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 40
    [InlineData("  aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  ")] // 40 depois do trim
    public void ShouldPass_WithANonEmptyKeyUpTo40Characters(string preset)
    {
        Assert.True(_sut.Validate(new AgentImagePresetSelectInfo { Preset = preset }).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 41
    public void ShouldFailWithImageNotFound_WhenTheKeyIsEmptyOrTooLong(string? preset)
    {
        var result = _sut.Validate(new AgentImagePresetSelectInfo { Preset = preset });

        Assert.False(result.IsValid);
        Assert.Equal("Imagem não encontrada.", Assert.Single(result.Errors).ErrorMessage);
    }
}
