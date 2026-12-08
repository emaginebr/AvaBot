using AvaBot.Application.Services.Payments;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>Feature 032 (research R11): CPF/CNPJ so com digitos, digito verificador e mascara.</summary>
public class CpfCnpjTest
{
    [Theory]
    [InlineData("52998224725")]
    [InlineData("529.982.247-25")]
    [InlineData("11222333000181")]
    [InlineData("11.222.333/0001-81")]
    public void IsValid_ShouldAccept_ValidDocuments_WithOrWithoutPunctuation(string value)
    {
        Assert.True(CpfCnpj.IsValid(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("52998224724")]
    [InlineData("11111111111")]
    [InlineData("00000000000000")]
    [InlineData("11222333000182")]
    [InlineData("5299822472")]
    [InlineData("123456789012")]
    [InlineData("abc")]
    public void IsValid_ShouldRefuse_InvalidDocuments(string? value)
    {
        Assert.False(CpfCnpj.IsValid(value));
    }

    [Fact]
    public void Normalize_ShouldKeepOnlyDigits()
    {
        Assert.Equal("52998224725", CpfCnpj.Normalize(" 529.982.247-25 "));
        Assert.Equal(string.Empty, CpfCnpj.Normalize(null));
    }

    [Theory]
    [InlineData("52998224725", "***.982.247-**")]
    [InlineData("11.222.333/0001-81", "**.222.333/0001-**")]
    [InlineData("12345", "***")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Mask_ShouldHideTheEdges(string? value, string? expected)
    {
        Assert.Equal(expected, CpfCnpj.Mask(value));
    }

    [Fact]
    public void Mask_ShouldNeverContainTheFullDocument()
    {
        Assert.DoesNotContain("52998224725", CpfCnpj.Mask("52998224725")!.Replace(".", "").Replace("-", ""));
        Assert.Equal("Informe um CPF ou CNPJ válido.", CpfCnpj.InvalidMessage);
    }
}
