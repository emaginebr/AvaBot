using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Options;
using AvaBot.API.Validators;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Tests.Application.Services;
using AvaBot.Tests.Application.Services.Payments;

namespace AvaBot.Tests.API.Validators;

/// <summary>
/// Feature 032 (T031/T046, contracts/api.md): validadores do cartao, do titular, do corpo de pagamento, da compra de
/// tokens, da assinatura, da troca de cartao e do CPF/CNPJ. As mensagens sao fixas e nunca repetem o valor enviado.
/// </summary>
public class PaymentValidatorsTest
{
    private const string CardNumber = "5162306219378829";

    private static readonly FixedTimeProvider Time = new() { Now = new DateTimeOffset(PaymentTestContext.Now) };
    private static readonly IOptions<PlansSettings> Plans = Options.Create(PlansSettings.CreateDefault());

    private readonly CreditCardInfoValidator _card = new(Time);
    private readonly CreditCardHolderInfoValidator _holder = new();
    private readonly PaymentInfoValidator _payment = new(Time);

    private static CreditCardInfo Card(Action<CreditCardInfo>? change = null)
    {
        var card = PaymentTestContext.TestCard();
        change?.Invoke(card);
        return card;
    }

    private static CreditCardHolderInfo Holder(Action<CreditCardHolderInfo>? change = null)
    {
        var holder = PaymentTestContext.TestHolder();
        change?.Invoke(holder);
        return holder;
    }

    /// <summary>Nenhuma mensagem (nem a da excecao) repete o valor enviado.</summary>
    private static void AssertNoEcho(ValidationResult result, params string[] values)
    {
        Assert.False(result.IsValid);
        var exceptionMessage = new ValidationException(result.Errors).Message;
        foreach (var value in values.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            Assert.All(result.Errors, e => Assert.DoesNotContain(value, e.ErrorMessage));
            Assert.DoesNotContain(value, exceptionMessage);
        }
    }

    // ---------- Cartao ----------

    [Fact]
    public void Card_ShouldAcceptTheTestCard()
    {
        Assert.True(_card.Validate(Card()).IsValid);
    }

    public static IEnumerable<object[]> InvalidCards() => new[]
    {
        new object[] { "holder", CreditCardInfoValidator.HolderNameMessage },
        new object[] { "number", CreditCardInfoValidator.NumberMessage },
        new object[] { "month", CreditCardInfoValidator.MonthMessage },
        new object[] { "year", CreditCardInfoValidator.YearMessage },
        new object[] { "expired", CreditCardInfoValidator.ExpiredMessage },
        new object[] { "ccv", CreditCardInfoValidator.CcvMessage }
    };

    [Theory]
    [MemberData(nameof(InvalidCards))]
    public void Card_ShouldFailWithAFixedMessage_WithoutEchoingTheValue(string field, string message)
    {
        var card = field switch
        {
            "holder" => Card(c => c.HolderName = " "),
            "number" => Card(c => c.Number = "5162306219378828"),
            "month" => Card(c => c.ExpiryMonth = "13"),
            "year" => Card(c => c.ExpiryYear = "20287"),
            "expired" => Card(c => { c.ExpiryMonth = "11"; c.ExpiryYear = "2026"; }),
            _ => Card(c => c.Ccv = "31")
        };

        var result = _card.Validate(card);

        var error = Assert.Single(result.Errors);
        Assert.Equal(message, error.ErrorMessage);
        AssertNoEcho(result, card.Number!, card.Ccv!, card.ExpiryYear!, "5162306219378828", "20287");
    }

    [Fact]
    public void Card_ShouldStopAtTheFirstError()
    {
        var result = _card.Validate(new CreditCardInfo());

        Assert.Single(result.Errors);
    }

    // ---------- Titular ----------

    [Fact]
    public void Holder_ShouldAcceptTheTestHolder()
    {
        Assert.True(_holder.Validate(Holder()).IsValid);
    }

    [Theory]
    [InlineData("name", CreditCardHolderInfoValidator.NameMessage)]
    [InlineData("email", CreditCardHolderInfoValidator.EmailMessage)]
    [InlineData("cpf", CpfCnpj.InvalidMessage)]
    [InlineData("cep", CreditCardHolderInfoValidator.PostalCodeMessage)]
    [InlineData("number", CreditCardHolderInfoValidator.AddressNumberMessage)]
    [InlineData("phone", CreditCardHolderInfoValidator.PhoneMessage)]
    public void Holder_ShouldFailWithAFixedMessage_WithoutEchoingTheValue(string field, string message)
    {
        var holder = field switch
        {
            "name" => Holder(h => h.Name = new string('A', 101)),
            "email" => Holder(h => h.Email = "nao-e-email-123987"),
            "cpf" => Holder(h => h.CpfCnpj = "52998224799"),
            "cep" => Holder(h => h.PostalCode = "0131010"),
            "number" => Holder(h => h.AddressNumber = "12345678901"),
            _ => Holder(h => h.Phone = "119999")
        };

        var result = _holder.Validate(holder);

        Assert.Equal(message, Assert.Single(result.Errors).ErrorMessage);
        AssertNoEcho(result, "nao-e-email-123987", "52998224799", "0131010", "12345678901", "119999");
    }

    // ---------- Corpo de pagamento ----------

    [Theory]
    [InlineData("pix")]
    [InlineData("boleto")]
    [InlineData("PIX")]
    public void Payment_ShouldAcceptPixAndBoleto_WithoutCard(string method)
    {
        Assert.True(_payment.Validate(new PaymentInfo { Method = method }).IsValid);
        Assert.True(_payment.Validate(new PaymentInfo { Method = method, CpfCnpj = PaymentTestContext.ValidCnpj }).IsValid);
    }

    [Fact]
    public void Payment_ShouldValidateTheNestedCard()
    {
        Assert.True(_payment.Validate(PaymentTestContext.Card()).IsValid);

        var payment = PaymentTestContext.Card();
        payment.CreditCard!.Ccv = "3";
        var result = _payment.Validate(payment);

        Assert.Equal(CreditCardInfoValidator.CcvMessage, Assert.Single(result.Errors).ErrorMessage);
        AssertNoEcho(result, CardNumber, "2028");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("cheque")]
    public void Payment_ShouldRequireAKnownMethod(string? method)
    {
        var result = _payment.Validate(new PaymentInfo { Method = method });

        Assert.Equal(TokenCheckoutService.PaymentMethodRequiredMessage, Assert.Single(result.Errors).ErrorMessage);
    }

    [Fact]
    public void Payment_ShouldRequireTheCardAndHolder_ForCreditCard()
    {
        var noCard = _payment.Validate(new PaymentInfo { Method = "credit_card", CreditCardHolder = Holder() });
        var noHolder = _payment.Validate(new PaymentInfo { Method = "credit_card", CreditCard = Card() });

        Assert.Equal(TokenCheckoutService.CardRequiredMessage, Assert.Single(noCard.Errors).ErrorMessage);
        Assert.Equal(TokenCheckoutService.CardRequiredMessage, Assert.Single(noHolder.Errors).ErrorMessage);
    }

    [Fact]
    public void Payment_ShouldRefuseAnInvalidDocument_WithoutEchoingIt()
    {
        var result = _payment.Validate(new PaymentInfo { Method = "pix", CpfCnpj = "11222333000199" });

        Assert.Equal(CpfCnpj.InvalidMessage, Assert.Single(result.Errors).ErrorMessage);
        AssertNoEcho(result, "11222333000199");
    }

    // ---------- Compra de tokens ----------

    [Fact]
    public void TokenPackPurchase_ShouldRequireACatalogPackAndThePayment()
    {
        var sut = new TokenPackPurchaseValidator(Plans);

        Assert.True(sut.Validate(new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = new PaymentInfo { Method = "pix" } }).IsValid);
        Assert.Equal(TokenPackService.InvalidPackMessage, Assert.Single(sut.Validate(new TokenPackPurchaseInfo
        {
            Tokens = 1_000_000, Payment = new PaymentInfo { Method = "pix" }
        }).Errors).ErrorMessage);
        Assert.Equal(TokenPackPurchaseValidator.PaymentRequiredMessage,
            Assert.Single(sut.Validate(new TokenPackPurchaseInfo { Tokens = 5_000_000 }).Errors).ErrorMessage);
    }

    [Fact]
    public void TokenPackPurchase_ShouldNotEchoTheCard()
    {
        var sut = new TokenPackPurchaseValidator(Plans);
        var payment = PaymentTestContext.Card();
        payment.CreditCard!.Number = "5162306219378820";

        var result = sut.Validate(new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = payment });

        Assert.Equal(CreditCardInfoValidator.NumberMessage, Assert.Single(result.Errors).ErrorMessage);
        AssertNoEcho(result, "5162306219378820", "318", "2028");
    }

    // ---------- Assinatura e troca de cartao ----------

    [Fact]
    public void SubscriptionCheckout_ShouldRequireAPaidActivePlan_ACycle_AndThePayment()
    {
        var sut = new SubscriptionCheckoutValidator(Plans, Time);

        Assert.True(sut.Validate(new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "annual", Payment = PaymentTestContext.Card() }).IsValid);
        Assert.Equal(SubscriptionCheckoutService.PaidPlanRequiredMessage, Assert.Single(sut.Validate(new SubscriptionCheckoutInfo
        {
            PlanKey = "free", BillingCycle = "monthly", Payment = PaymentTestContext.Pix()
        }).Errors).ErrorMessage);
        Assert.Equal(AgentPlanService.BillingCycleRequiredMessage, Assert.Single(sut.Validate(new SubscriptionCheckoutInfo
        {
            PlanKey = "business", BillingCycle = "semanal", Payment = PaymentTestContext.Pix()
        }).Errors).ErrorMessage);
        Assert.Equal(TokenPackPurchaseValidator.PaymentRequiredMessage, Assert.Single(sut.Validate(new SubscriptionCheckoutInfo
        {
            PlanKey = "business", BillingCycle = "monthly"
        }).Errors).ErrorMessage);
    }

    [Fact]
    public void SubscriptionCheckout_ShouldRefuseAnInactivePlan()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Business)!.Active = false;
        var sut = new SubscriptionCheckoutValidator(Options.Create(catalog), Time);

        var result = sut.Validate(new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = PaymentTestContext.Pix() });

        Assert.Equal(SubscriptionCheckoutService.PaidPlanRequiredMessage, Assert.Single(result.Errors).ErrorMessage);
    }

    [Fact]
    public void SubscriptionCardUpdate_ShouldValidateTheCardAndHolder_WithoutEcho()
    {
        var sut = new SubscriptionCardUpdateValidator(Time);

        Assert.True(sut.Validate(new SubscriptionCardUpdateInfo { CreditCard = Card(), CreditCardHolder = Holder() }).IsValid);
        Assert.Equal(TokenCheckoutService.CardRequiredMessage,
            Assert.Single(sut.Validate(new SubscriptionCardUpdateInfo { CreditCardHolder = Holder() }).Errors).ErrorMessage);

        var expired = sut.Validate(new SubscriptionCardUpdateInfo
        {
            CreditCard = Card(c => { c.ExpiryMonth = "01"; c.ExpiryYear = "2025"; }),
            CreditCardHolder = Holder()
        });
        Assert.Equal(CreditCardInfoValidator.ExpiredMessage, Assert.Single(expired.Errors).ErrorMessage);
        AssertNoEcho(expired, CardNumber, "2025", "318");
    }

    // ---------- Cartao salvo (feature 034, T026) ----------

    public static IEnumerable<object?[]> SavedCardCombinations() => new[]
    {
        // method, card, holder, saveCard, useSavedCard, erro esperado (nulo = valido)
        new object?[] { "credit_card", true, true, false, false, null },
        new object?[] { "credit_card", true, true, true, false, null },
        new object?[] { "credit_card", false, false, false, true, null },
        new object?[] { "CREDIT_CARD", false, false, false, true, null },
        new object?[] { "pix", false, false, false, false, null },
        new object?[] { "pix", false, false, true, false, SavedCardService.CreditCardOnlyMessage },
        new object?[] { "pix", false, false, false, true, SavedCardService.CreditCardOnlyMessage },
        new object?[] { "boleto", false, false, true, true, SavedCardService.CreditCardOnlyMessage },
        new object?[] { "credit_card", true, true, false, true, SavedCardService.SavedCardWithCardDataMessage },
        new object?[] { "credit_card", true, false, false, true, SavedCardService.SavedCardWithCardDataMessage },
        new object?[] { "credit_card", false, true, false, true, SavedCardService.SavedCardWithCardDataMessage },
        new object?[] { "credit_card", false, false, true, true, SavedCardService.SavedCardWithCardDataMessage },
        new object?[] { "credit_card", false, false, true, false, TokenCheckoutService.CardRequiredMessage },
        new object?[] { "credit_card", false, false, false, false, TokenCheckoutService.CardRequiredMessage }
    };

    [Theory]
    [MemberData(nameof(SavedCardCombinations))]
    public void Payment_ShouldValidateTheSaveCardAndUseSavedCardCombinations(string method, bool card, bool holder, bool saveCard,
        bool useSavedCard, string? expected)
    {
        var payment = new PaymentInfo
        {
            Method = method,
            CreditCard = card ? Card() : null,
            CreditCardHolder = holder ? Holder() : null,
            SaveCard = saveCard,
            UseSavedCard = useSavedCard
        };

        var result = _payment.Validate(payment);

        if (expected == null)
        {
            Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));
        }
        else
        {
            Assert.Equal(expected, Assert.Single(result.Errors).ErrorMessage);
            AssertNoEcho(result, CardNumber, "318", "2028");
        }
    }

    [Fact]
    public void Payment_WithSavedCard_ShouldNotValidateTheAbsentCard()
    {
        // Com o cartao salvo, o CPF/CNPJ opcional ainda e conferido.
        var result = _payment.Validate(new PaymentInfo { Method = "credit_card", UseSavedCard = true, CpfCnpj = "11222333000199" });

        Assert.Equal(CpfCnpj.InvalidMessage, Assert.Single(result.Errors).ErrorMessage);
    }

    [Fact]
    public void Payment_WithSaveCard_ShouldStillValidateTheNestedCard()
    {
        var payment = PaymentTestContext.Card();
        payment.SaveCard = true;
        payment.CreditCard!.Number = "5162306219378820";

        var result = _payment.Validate(payment);

        Assert.Equal(CreditCardInfoValidator.NumberMessage, Assert.Single(result.Errors).ErrorMessage);
        AssertNoEcho(result, "5162306219378820");
    }

    [Fact]
    public void TokenPackPurchase_AndSubscriptionCheckout_ShouldAcceptTheSavedCard()
    {
        var savedCard = new PaymentInfo { Method = "credit_card", UseSavedCard = true };

        Assert.True(new TokenPackPurchaseValidator(Plans).Validate(new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = savedCard }).IsValid);
        Assert.True(new SubscriptionCheckoutValidator(Plans, Time)
            .Validate(new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = savedCard }).IsValid);

        var mixed = new SubscriptionCheckoutValidator(Plans, Time).Validate(new SubscriptionCheckoutInfo
        {
            PlanKey = "business", BillingCycle = "monthly",
            Payment = new PaymentInfo { Method = "credit_card", UseSavedCard = true, CreditCard = Card() }
        });
        Assert.Equal(SavedCardService.SavedCardWithCardDataMessage, Assert.Single(mixed.Errors).ErrorMessage);
        AssertNoEcho(mixed, CardNumber, "318");
    }

    [Theory]
    [InlineData(true, true, false, false, null)]
    [InlineData(true, true, true, false, null)]
    [InlineData(false, false, false, true, null)]
    [InlineData(true, true, false, true, SavedCardService.SavedCardWithCardDataMessage)]
    [InlineData(false, true, false, true, SavedCardService.SavedCardWithCardDataMessage)]
    [InlineData(false, false, true, true, SavedCardService.SavedCardWithCardDataMessage)]
    [InlineData(false, false, true, false, TokenCheckoutService.CardRequiredMessage)]
    public void SubscriptionCardUpdate_ShouldValidateTheSavedCardCombinations(bool card, bool holder, bool saveCard, bool useSavedCard,
        string? expected)
    {
        var result = new SubscriptionCardUpdateValidator(Time).Validate(new SubscriptionCardUpdateInfo
        {
            CreditCard = card ? Card() : null,
            CreditCardHolder = holder ? Holder() : null,
            SaveCard = saveCard,
            UseSavedCard = useSavedCard
        });

        if (expected == null)
            Assert.True(result.IsValid);
        else
        {
            Assert.Equal(expected, Assert.Single(result.Errors).ErrorMessage);
            AssertNoEcho(result, CardNumber, "318", "2028");
        }
    }

    // ---------- CPF/CNPJ do pagador ----------

    [Theory]
    [InlineData(PaymentTestContext.ValidCpf, true)]
    [InlineData("529.982.247-25", true)]
    [InlineData(PaymentTestContext.ValidCnpj, true)]
    [InlineData("52998224700", false)]
    [InlineData(null, false)]
    public void BillingProfile_ShouldRequireAValidDocument(string? value, bool valid)
    {
        var result = new BillingProfileValidator().Validate(new BillingProfileUpdateInfo { CpfCnpj = value });

        Assert.Equal(valid, result.IsValid);
        if (!valid)
        {
            Assert.Equal(CpfCnpj.InvalidMessage, Assert.Single(result.Errors).ErrorMessage);
            AssertNoEcho(result, value ?? string.Empty);
        }
    }

    // ---------- ToString dos DTOs com dados sensiveis ----------

    [Fact]
    public void SensitiveDtos_ShouldNotExposeTheCard_InToString()
    {
        var payment = PaymentTestContext.Card();
        var texts = new[]
        {
            payment.CreditCard!.ToString(),
            payment.CreditCardHolder!.ToString(),
            payment.ToString(),
            new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = payment }.ToString(),
            new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = payment }.ToString(),
            new SubscriptionCardUpdateInfo { CreditCard = payment.CreditCard, CreditCardHolder = payment.CreditCardHolder }.ToString(),
            new BillingProfileUpdateInfo { CpfCnpj = PaymentTestContext.ValidCpf }.ToString()
        };

        foreach (var text in texts)
        {
            Assert.DoesNotContain(CardNumber, text);
            Assert.DoesNotContain("318", text);
            Assert.DoesNotContain("2028", text);
            Assert.DoesNotContain(PaymentTestContext.ValidCpf, text);
            Assert.DoesNotContain("titular@exemplo.com", text);
        }
        Assert.Equal("***", texts[0]);
        Assert.Equal("***", texts[1]);
    }
}
