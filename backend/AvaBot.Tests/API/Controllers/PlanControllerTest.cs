using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.API.Controllers;
using AvaBot.API.Validators;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Tests.Application.Services.Payments;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Feature 032 (T032/T042, contracts/api.md): catalogo com preco dos pacotes e disponibilidade do pagamento; PUT do
/// plano pago responde 402 com requiresPayment; compra de pacote 201/400/402/409/503.
/// </summary>
public class PlanControllerTest
{
    private readonly PaymentTestContext _ctx = new();

    public PlanControllerTest()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_1" });
        _ctx.AsaasMock.Setup(a => a.GetPixQrCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasPixQrCodeInfo { Payload = "000201" });
        _ctx.PlanChanges.Setup(r => r.ListByAgentAsync(AgentId, It.IsAny<int>())).ReturnsAsync(new List<AgentPlanChange>());
    }

    public static PlanController Create(PaymentTestContext ctx, long userId = OwnerId)
    {
        var plans = Options.Create(ctx.Plans);
        var controller = new PlanController(ctx.PlanService, ctx.TokenPacks, ctx.TokenCheckout,
            new AgentPlanChangeInfoValidator(plans), new TokenPackPurchaseValidator(plans)).WithUser(userId);
        controller.HttpContext.Connection.RemoteIpAddress = IPAddress.Parse(RemoteIp);
        return controller;
    }

    private static TokenPackPurchaseInfo Pack(long tokens = 5_000_000, PaymentInfo? payment = null) =>
        new() { Tokens = tokens, Payment = payment ?? Pix() };

    // ---------- Catalogo ----------

    [Fact]
    public void GetCatalog_ShouldBringThePackPrices_AndThePaymentAvailability()
    {
        var ok = Assert.IsType<OkObjectResult>(Create(_ctx).GetCatalog());
        var catalog = Assert.IsType<Result<PlanCatalogInfo>>(ok.Value).Dados!;

        Assert.Equal(new long[] { 2_000_000, 5_000_000, 10_000_000 }, catalog.TokenPackPrices.Select(p => p.Tokens));
        Assert.True(catalog.TokenPackPrices[0].Available);
        Assert.Equal(9.90m, catalog.TokenPackPrices[0].PriceBrl);
        Assert.Equal(24.75m, catalog.TokenPackPrices[1].PriceBrl);
        Assert.True(catalog.Payments.Enabled);
    }

    [Fact]
    public void GetCatalog_ShouldFlagConsultingOnlyOnMax_AsAJsonField()
    {
        var ok = Assert.IsType<OkObjectResult>(Create(_ctx).GetCatalog());
        var plans = Assert.IsType<Result<PlanCatalogInfo>>(ok.Value).Dados!.Plans;

        // Feature 033 (T021): "consulting" so no Max; nos demais vem false.
        Assert.Equal(new[] { PlanKeys.Max }, plans.Where(p => p.Consulting).Select(p => p.Key));
        Assert.Equal(PlanKeys.All.Count, plans.Count);
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(plans.Single(p => p.Key == PlanKeys.Max)));
        Assert.True(json.RootElement.GetProperty("consulting").GetBoolean());
    }

    [Fact]
    public void GetCatalog_ShouldShowTheNewPrices_WithTheAnnualDerivedFromTheMonthly()
    {
        // O contexto de pagamento usa precos fixos de cenario; aqui volta aos da feature 033.
        foreach (var plan in PlansSettings.CreateDefault().Items)
            _ctx.Plans.Find(plan.Key)!.MonthlyPrice = plan.MonthlyPrice;

        var ok = Assert.IsType<OkObjectResult>(Create(_ctx).GetCatalog());
        var plans = Assert.IsType<Result<PlanCatalogInfo>>(ok.Value).Dados!.Plans.ToDictionary(p => p.Key);

        Assert.Equal(199m, plans[PlanKeys.Pro].MonthlyPrice);
        Assert.Equal(399m, plans[PlanKeys.Business].MonthlyPrice);
        Assert.Equal(990m, plans[PlanKeys.BusinessBI].MonthlyPrice);
        Assert.Equal(159.20m, plans[PlanKeys.Pro].AnnualMonthlyPrice);
        Assert.Equal(1910.40m, plans[PlanKeys.Pro].AnnualTotalPrice);
        Assert.Equal(3830.40m, plans[PlanKeys.Business].AnnualTotalPrice);
        Assert.Equal(9504m, plans[PlanKeys.BusinessBI].AnnualTotalPrice);
        Assert.All(plans.Values, p => Assert.Equal(p.AnnualMonthlyPrice * 12, p.AnnualTotalPrice));
    }

    [Fact]
    public void GetCatalog_ShouldShowPaymentOff_WithoutTheKey()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);

        var ok = Assert.IsType<OkObjectResult>(Create(_ctx).GetCatalog());

        Assert.False(Assert.IsType<Result<PlanCatalogInfo>>(ok.Value).Dados!.Payments.Enabled);
    }

    // ---------- PUT do plano ----------

    [Theory]
    [InlineData("business", "monthly")]
    [InlineData("basic", "annual")]
    public async Task Change_ShouldReturn402_WithRequiresPayment_ForAPaidPlanWithoutSubscription(string plan, string cycle)
    {
        var result = Assert.IsType<ObjectResult>(await Create(_ctx).Change(AgentId,
            new AgentPlanChangeInfo { PlanKey = plan, BillingCycle = cycle }));

        Assert.Equal(402, result.StatusCode);
        var body = Assert.IsType<Result<RequiresPaymentInfo>>(result.Value);
        Assert.False(body.Sucesso);
        Assert.Equal(PaymentRequiredException.DefaultMessage, body.Mensagem);
        Assert.Equal(new[] { PaymentRequiredException.ErrorCode }, body.Erros);
        Assert.True(body.Dados!.RequiresPayment);
        Assert.Equal(plan, body.Dados.PlanKey);
        Assert.Equal(cycle, body.Dados.BillingCycle);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Change_ShouldReturn402_ForAnUpgrade_EvenWithASubscription()
    {
        _ctx.Agent.PlanKey = PlanKeys.Pro;
        _ctx.SeedSubscription(PlanKeys.Pro);

        var result = Assert.IsType<ObjectResult>(await Create(_ctx).Change(AgentId,
            new AgentPlanChangeInfo { PlanKey = "max", BillingCycle = "monthly" }));

        Assert.Equal(402, result.StatusCode);
        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Change_ShouldScheduleAPaidDowngrade_With200()
    {
        _ctx.Agent.PlanKey = PlanKeys.Max;
        var subscription = _ctx.SeedSubscription(PlanKeys.Max);
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionAsync("sub_1", It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });

        var raw = await Create(_ctx).Change(AgentId, new AgentPlanChangeInfo { PlanKey = "business", BillingCycle = "monthly" });
        var ok = Assert.IsType<OkObjectResult>(raw);

        Assert.Equal("business", Assert.IsType<Result<AgentPlanInfo>>(ok.Value).Dados!.Scheduled!.PlanKey);
        Assert.Equal(PlanKeys.Business, subscription.ScheduledPlanKey);
        Assert.Equal(PlanKeys.Max, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Change_ShouldReturn503_WhenTheScheduleNeedsTheAsaasAndPaymentIsOff()
    {
        _ctx.Agent.PlanKey = PlanKeys.Max;
        _ctx.SeedSubscription(PlanKeys.Max);
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);

        var result = Assert.IsType<ObjectResult>(await Create(_ctx).Change(AgentId,
            new AgentPlanChangeInfo { PlanKey = "business", BillingCycle = "monthly" }));

        Assert.Equal(503, result.StatusCode);
    }

    [Fact]
    public async Task Change_ShouldReturn400_ForAnUnknownPlan_And403_ForAMember()
    {
        Assert.IsType<BadRequestObjectResult>(await Create(_ctx).Change(AgentId,
            new AgentPlanChangeInfo { PlanKey = "platinum", BillingCycle = "monthly" }));
        var member = Assert.IsType<ObjectResult>(await Create(_ctx, MemberId).Change(AgentId,
            new AgentPlanChangeInfo { PlanKey = "business", BillingCycle = "monthly" }));
        Assert.Equal(403, member.StatusCode);
    }

    // ---------- Compra de pacote ----------

    [Fact]
    public async Task BuyTokenPack_ShouldReturn201_WithThePixCheckout()
    {
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment("pay_100", AsaasPaymentStatus.PENDING));

        var result = Assert.IsType<ObjectResult>(await Create(_ctx).BuyTokenPack(AgentId, Pack(), default));

        Assert.Equal(201, result.StatusCode);
        var body = Assert.IsType<Result<PaymentCheckoutInfo>>(result.Value);
        Assert.Equal("Pagamento criado", body.Mensagem);
        Assert.Equal("000201", body.Dados!.Pix!.Payload);
        Assert.Empty(_ctx.TokenLotRepo.Items);
    }

    [Fact]
    public async Task BuyTokenPack_ShouldReturn201_Paid_WhenTheCardIsApproved()
    {
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment("pay_100", AsaasPaymentStatus.CONFIRMED, billingType: AsaasBillingType.CREDIT_CARD));

        var result = Assert.IsType<ObjectResult>(await Create(_ctx).BuyTokenPack(AgentId, Pack(payment: Card()), default));

        Assert.Equal(201, result.StatusCode);
        Assert.Equal("Pagamento confirmado", Assert.IsType<Result<PaymentCheckoutInfo>>(result.Value).Mensagem);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
    }

    [Fact]
    public async Task BuyTokenPack_ShouldReturn400_ForThePackBelowTheMinimum_OrOutOfTheCatalog()
    {
        // Feature 035: o antigo pacote de 1 milhao (abaixo do minimo) saiu do catalogo: 400 com a mensagem da spec.
        var below = Assert.IsType<BadRequestObjectResult>(await Create(_ctx).BuyTokenPack(AgentId, Pack(1_000_000), default));
        var unknown = Assert.IsType<BadRequestObjectResult>(await Create(_ctx).BuyTokenPack(AgentId, Pack(3_000_000), default));

        Assert.Equal(TokenPackService.InvalidPackMessage, Assert.IsType<Result<object>>(below.Value).Mensagem);
        Assert.Equal(TokenPackService.InvalidPackMessage, Assert.IsType<Result<object>>(unknown.Value).Mensagem);
    }

    [Fact]
    public async Task BuyTokenPack_ShouldReturn402_WhenTheCardIsRefused()
    {
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var result = Assert.IsType<ObjectResult>(await Create(_ctx).BuyTokenPack(AgentId, Pack(payment: Card()), default));

        Assert.Equal(402, result.StatusCode);
        Assert.Equal(new[] { "payment_refused" }, Assert.IsType<Result<PaymentCheckoutInfo?>>(result.Value).Erros);
    }

    [Fact]
    public async Task BuyTokenPack_ShouldReturn409_WithThePendingCheckout()
    {
        var pending = _ctx.SeedTokenPurchase(createdAt: Now.AddMinutes(-1));
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_100", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment("pay_100", AsaasPaymentStatus.PENDING));

        var result = Assert.IsType<ConflictObjectResult>(await Create(_ctx).BuyTokenPack(AgentId, Pack(), default));

        var body = Assert.IsType<Result<PaymentCheckoutInfo>>(result.Value);
        Assert.Equal(new[] { "payment_pending" }, body.Erros);
        Assert.Equal(pending.AgentPurchaseId, body.Dados!.PurchaseId);
    }

    [Fact]
    public async Task BuyTokenPack_ShouldReturn503_WhenPaymentIsOff_And403_ForAMember()
    {
        var member = Assert.IsType<ObjectResult>(await Create(_ctx, MemberId).BuyTokenPack(AgentId, Pack(), default));
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        var off = Assert.IsType<ObjectResult>(await Create(_ctx).BuyTokenPack(AgentId, Pack(), default));

        Assert.Equal(403, member.StatusCode);
        Assert.Equal(503, off.StatusCode);
        Assert.Equal(new[] { "payment_unavailable" }, Assert.IsType<Result<object>>(off.Value).Erros);
    }

    [Fact]
    public void BuyTokenPack_ShouldBeMarkedAsSensitive()
    {
        var method = typeof(PlanController).GetMethod(nameof(PlanController.BuyTokenPack))!;

        Assert.NotNull(method.GetCustomAttributes(typeof(AvaBot.API.Filters.SensitivePayloadAttribute), true).SingleOrDefault());
    }
}
