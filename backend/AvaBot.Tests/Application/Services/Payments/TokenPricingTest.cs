using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO.Settings;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>Feature 032 (research R3): preco dos pacotes em US$ e R$ com a cotacao fixa, arredondamento e minimo.</summary>
public class TokenPricingTest
{
    private static TokenPricing Create(PaymentsSettings? settings = null) => new(Options.Create(settings ?? new PaymentsSettings()));

    [Theory]
    [InlineData(1_000_000, 0.90, 4.95, false)]
    [InlineData(5_000_000, 4.50, 24.75, true)]
    [InlineData(10_000_000, 9.00, 49.50, true)]
    public void Prices_ShouldFollowTheDefaultRate_OfRs550(long tokens, double usd, double brl, bool available)
    {
        var sut = Create();

        Assert.Equal((decimal)usd, sut.PriceUsd(tokens));
        Assert.Equal((decimal)brl, sut.PriceBrl(tokens));
        Assert.Equal(available, sut.IsAvailable(tokens));
    }

    [Fact]
    public void List_ShouldMarkTheOneMillionPackUnavailable_WithTheMinimumMessage()
    {
        var sut = Create();

        var list = sut.List(new long[] { 10_000_000, 1_000_000, 5_000_000, 5_000_000, 0, -3 });

        Assert.Equal(new long[] { 1_000_000, 5_000_000, 10_000_000 }, list.Select(p => p.Tokens));
        var one = list[0];
        Assert.False(one.Available);
        Assert.Equal(4.95m, one.PriceBrl);
        Assert.Equal(0.90m, one.PriceUsd);
        Assert.Equal("Valor abaixo do mínimo de R$ 5,00 para pagamento.", one.UnavailableReason);
        Assert.Equal(sut.BelowMinimumMessage, one.UnavailableReason);
        Assert.True(list[1].Available);
        Assert.Null(list[1].UnavailableReason);
        Assert.Equal(24.75m, list[1].PriceBrl);
        Assert.Equal(49.50m, list[2].PriceBrl);
    }

    [Fact]
    public void PriceBrl_ShouldRoundAwayFromZero_FromTheUnroundedDollarValue()
    {
        // 1 token: 0,0000009 US$ x 5,55 = 0,000004995 -> 0,00; 1.111.111 tokens: 0,9999999 US$ x 5,55 = 5,5499994 -> 5,55.
        var sut = Create(new PaymentsSettings { UsdBrlRate = 5.55m });

        Assert.Equal(5.55m, sut.PriceBrl(1_111_111));
        Assert.Equal(1.00m, sut.PriceUsd(1_111_111));

        // Ponto medio exato: 0,005 vira 0,01 (AwayFromZero), nao 0,00 (banker's).
        var midpoint = Create(new PaymentsSettings { TokenCostUsdPerMillion = 0.005m, TokenMarkup = 1m, UsdBrlRate = 1m });
        Assert.Equal(0.01m, midpoint.PriceBrl(1_000_000));
        Assert.Equal(0.01m, midpoint.PriceUsd(1_000_000));
    }

    [Fact]
    public void IsAvailable_ShouldAcceptExactlyTheMinimum_AndRefuseZeroOrNegative()
    {
        // 1M = R$ 4,95: com minimo de R$ 4,95 passa a valer.
        var sut = Create(new PaymentsSettings { MinimumChargeBrl = 4.95m });

        Assert.True(sut.IsAvailable(1_000_000));
        Assert.False(sut.IsAvailable(0));
        Assert.False(sut.IsAvailable(-1_000_000));
        Assert.Equal(4.95m, sut.MinimumChargeBrl);
        Assert.Equal("Valor abaixo do mínimo de R$ 4,95 para pagamento.", sut.BelowMinimumMessage);
    }

    [Fact]
    public void Prices_ShouldFollowTheConfiguredRate()
    {
        var sut = Create(new PaymentsSettings { UsdBrlRate = 6.00m });

        Assert.Equal(5.40m, sut.PriceBrl(1_000_000));
        Assert.True(sut.IsAvailable(1_000_000));
    }
}
