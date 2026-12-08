using AvaBot.Application.Services.Payments;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>Feature 032 (research R4): regras do cartao (Luhn, validade, CCV, CEP, telefone) e conversao para o Asaas.</summary>
public class PaymentCardRulesTest
{
    private static readonly DateTime Now = new(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("5162306219378829", true)]
    [InlineData("5162 3062 1937 8829", true)]
    [InlineData("5162-3062-1937-8829", true)]
    [InlineData("4111111111111111", true)]
    [InlineData("5162306219378828", false)]
    [InlineData("516230621937882a", false)]
    [InlineData("411111111111", false)]
    [InlineData("41111111111111111111", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidNumber_ShouldApplyLuhn_AndTheLength(string? number, bool expected)
    {
        Assert.Equal(expected, PaymentCardRules.IsValidNumber(number));
    }

    [Theory]
    [InlineData("05", 5)]
    [InlineData("5", 5)]
    [InlineData("12", 12)]
    [InlineData("13", null)]
    [InlineData("00", null)]
    [InlineData("005", null)]
    [InlineData("ab", null)]
    [InlineData(null, null)]
    public void ParseMonth_ShouldAcceptOneToTwelve(string? month, int? expected)
    {
        Assert.Equal(expected, PaymentCardRules.ParseMonth(month));
    }

    [Theory]
    [InlineData("2028", 2028)]
    [InlineData("28", 2028)]
    [InlineData("228", null)]
    [InlineData("20x8", null)]
    [InlineData("", null)]
    public void ParseYear_ShouldAcceptTwoOrFourDigits(string? year, int? expected)
    {
        Assert.Equal(expected, PaymentCardRules.ParseYear(year));
    }

    [Theory]
    [InlineData("12", "2026", true)]
    [InlineData("11", "2026", false)]
    [InlineData("01", "2027", true)]
    [InlineData("05", "2028", true)]
    [InlineData("13", "2028", false)]
    public void IsNotExpired_ShouldAcceptUntilTheLastDayOfTheMonth(string month, string year, bool expected)
    {
        Assert.Equal(expected, PaymentCardRules.IsNotExpired(month, year, Now));
    }

    [Theory]
    [InlineData("318", true)]
    [InlineData("1234", true)]
    [InlineData("12", false)]
    [InlineData("12345", false)]
    [InlineData("31a", false)]
    [InlineData(null, false)]
    public void IsValidCcv_ShouldAcceptThreeOrFourDigits(string? ccv, bool expected)
    {
        Assert.Equal(expected, PaymentCardRules.IsValidCcv(ccv));
    }

    [Theory]
    [InlineData("01310100", true)]
    [InlineData("01310-100", true)]
    [InlineData("0131010", false)]
    [InlineData("0131010a", false)]
    public void IsValidPostalCode_ShouldRequireEightDigits(string postalCode, bool expected)
    {
        Assert.Equal(expected, PaymentCardRules.IsValidPostalCode(postalCode));
    }

    [Fact]
    public void ToAsaas_ShouldNormalizeTheCard_AndSplitPhoneAndMobile()
    {
        var card = PaymentCardRules.ToAsaas(new CreditCardInfo
        {
            HolderName = " NOME ", Number = "5162 3062 1937 8829", ExpiryMonth = "5", ExpiryYear = "28", Ccv = " 318 "
        });
        Assert.Equal("NOME", card.HolderName);
        Assert.Equal("5162306219378829", card.Number);
        Assert.Equal("05", card.ExpiryMonth);
        Assert.Equal("2028", card.ExpiryYear);
        Assert.Equal("318", card.Ccv);

        var mobile = PaymentCardRules.ToAsaas(new CreditCardHolderInfo { CpfCnpj = "529.982.247-25", PostalCode = "01310-100", Phone = "(11) 99999-9999" });
        Assert.Equal("52998224725", mobile.CpfCnpj);
        Assert.Equal("01310100", mobile.PostalCode);
        Assert.Equal("11999999999", mobile.MobilePhone);
        Assert.Null(mobile.Phone);

        var landline = PaymentCardRules.ToAsaas(new CreditCardHolderInfo { Phone = "1133334444" });
        Assert.Equal("1133334444", landline.Phone);
        Assert.Null(landline.MobilePhone);
    }

    [Fact]
    public void CardObjects_ShouldHideTheirContent_InToString()
    {
        var card = PaymentCardRules.ToAsaas(PaymentTestContext.TestCard());
        var holder = PaymentCardRules.ToAsaas(PaymentTestContext.TestHolder());

        Assert.Equal("***", card.ToString());
        Assert.Equal("***", holder.ToString());
    }
}
