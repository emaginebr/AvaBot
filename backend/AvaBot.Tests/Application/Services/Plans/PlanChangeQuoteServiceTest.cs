using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Tests.Application.Services.Payments;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>
/// Feature 035 (T024, research R2/R6): cotacao da troca de plano e previa (GET agents/{id}/plan/preview). Tipo da
/// troca nos seis casos, credito zero sem periodo pago (Gratuito, congelado, sem compra), compra achada pelo lote do
/// plano, Basic sem lote pela ultima compra, renovacao paga aguardando apply_at somada inteira e excedente com o total
/// no minimo. Precos dos cenarios: Basic 120, Pro 490, Business 990, Business + BI 1990, Max 2500.
/// </summary>
public class PlanChangeQuoteServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private PlanChangeQuoteService Sut => _ctx.Quotes;

    private static readonly DateTime Now = PaymentTestContext.Now;

    /// <summary>00:00 de Brasilia do dia, em UTC.</summary>
    private static DateTime Midnight(int year, int month, int day) => new(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    // Periodo mensal pago em 29/11: V = 29/12, cobertura ate 30/12 00:00. Em 08/12 (10o dia, 10 usados) restam 20 de 30.
    private static readonly DateTime PeriodStart = Midnight(2026, 11, 29);
    private static readonly DateTime PeriodEnd = Midnight(2026, 12, 30);

    private PlanDefinition Plan(string key) => _ctx.Plans.Find(key)!;

    private void AgentOn(string planKey, BillingCycle cycle = BillingCycle.Monthly)
    {
        _ctx.Agent.PlanKey = planKey;
        _ctx.Agent.BillingCycle = cycle;
        _ctx.Agent.PlanStartedAt = PeriodStart;
        _ctx.Agent.PlanRenewsAt = PeriodEnd;
    }

    private AgentPurchase SeedPaidPlanPurchase(string planKey, decimal amount, PurchaseType type = PurchaseType.Upgrade,
        BillingCycle cycle = BillingCycle.Monthly, DateTime? appliedAt = null) =>
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = PaymentTestContext.AgentId,
            Type = type,
            FromPlanKey = PlanKeys.Free,
            ToPlanKey = planKey,
            BillingCycle = cycle,
            Amount = amount,
            PaymentStatus = PurchasePaymentStatus.Paid,
            PaymentMethod = PaymentMethod.CreditCard,
            GatewayPaymentId = $"pay_{_ctx.Purchases.Items.Count + 1}",
            UserId = PaymentTestContext.OwnerId,
            CreatedAt = PeriodStart,
            PaidAt = PeriodStart,
            AppliedAt = appliedAt ?? PeriodStart,
            Agent = _ctx.Agent
        });

    private AgentTokenLot SeedPlanLot(AgentPurchase purchase, string planKey, DateTime startsAt, DateTime expiresAt)
    {
        var lot = new AgentTokenLot
        {
            AgentId = PaymentTestContext.AgentId,
            Source = TokenLotSource.Plan,
            AgentPurchaseId = purchase.AgentPurchaseId,
            PlanKey = planKey,
            TokensGranted = Plan(planKey).MonthlyTokens,
            StartsAt = startsAt,
            ExpiresAt = expiresAt,
            CreatedAt = startsAt
        };
        _ctx.TokenLotRepo.Items.Add(lot);
        return lot;
    }

    /// <summary>Agente no plano, com a compra paga do periodo e o lote dela (o periodo em vigor).</summary>
    private AgentPurchase PaidPeriodOn(string planKey, decimal amount)
    {
        AgentOn(planKey);
        var purchase = SeedPaidPlanPurchase(planKey, amount);
        SeedPlanLot(purchase, planKey, PeriodStart, PeriodEnd);
        return purchase;
    }

    /// <summary>Renovacao com downgrade paga antes do vencimento, aguardando apply_at.</summary>
    private AgentPurchase SeedDeferredRenewal(string toPlan, decimal amount, AgentSubscription subscription)
    {
        var renewal = SeedPaidPlanPurchase(toPlan, amount, PurchaseType.Renewal);
        renewal.AgentSubscriptionId = subscription.AgentSubscriptionId;
        renewal.FromPlanKey = subscription.PlanKey;
        renewal.PaidAt = Now.AddDays(-1);
        renewal.CreatedAt = Now.AddDays(-2);
        renewal.AppliedAt = null;
        renewal.ApplyAt = _ctx.Agent.PlanRenewsAt;
        _ctx.Purchases.Applied.Remove(renewal.AgentPurchaseId);
        return renewal;
    }

    // ---------- Tipo da troca (os seis casos) ----------

    [Theory]
    [InlineData(PlanKeys.Pro, BillingCycle.Monthly, PlanKeys.Business, BillingCycle.Monthly, PlanChangeKinds.Upgrade, true)]
    [InlineData(PlanKeys.Business, BillingCycle.Monthly, PlanKeys.Pro, BillingCycle.Monthly, PlanChangeKinds.Downgrade, false)]
    [InlineData(PlanKeys.Business, BillingCycle.Monthly, PlanKeys.Business, BillingCycle.Annual, PlanChangeKinds.ToAnnual, true)]
    [InlineData(PlanKeys.Business, BillingCycle.Annual, PlanKeys.Business, BillingCycle.Monthly, PlanChangeKinds.ToMonthly, false)]
    [InlineData(PlanKeys.Business, BillingCycle.Monthly, PlanKeys.Free, BillingCycle.Monthly, PlanChangeKinds.Cancel, false)]
    [InlineData(PlanKeys.Business, BillingCycle.Monthly, PlanKeys.Business, BillingCycle.Monthly, PlanChangeKinds.Current, false)]
    public async Task Quote_ShouldClassifyTheChange(string currentPlan, BillingCycle currentCycle, string targetPlan, BillingCycle targetCycle,
        string expectedKind, bool chargeNow)
    {
        AgentOn(currentPlan, currentCycle);
        var subscription = _ctx.SeedSubscription(currentPlan, currentCycle);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(targetPlan), targetCycle, subscription);

        Assert.Equal(expectedKind, quote.ChangeKind);
        Assert.Equal(chargeNow, quote.ChargeNow);
    }

    [Fact]
    public async Task Quote_Downgrade_ShouldTakeEffectAtTheEndOfThePaidPeriod_WithoutChargingNow()
    {
        PaidPeriodOn(PlanKeys.Business, 990m);
        var subscription = _ctx.SeedSubscription(PlanKeys.Business);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Pro), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.Downgrade, quote.ChangeKind);
        Assert.False(quote.ChargeNow);
        Assert.Equal(0m, quote.TotalAmount);
        Assert.Equal(0m, quote.ProrationCredit);
        Assert.Equal(PeriodEnd, quote.EffectiveAt);
        Assert.Equal(490m, quote.NextChargeAmount);
        Assert.Equal(new DateOnly(2026, 12, 29), quote.NextChargeDate);
    }

    [Fact]
    public async Task Quote_ToMonthly_ShouldBeScheduledForTheEndOfTheAnnualPeriod()
    {
        AgentOn(PlanKeys.Business, BillingCycle.Annual);
        var subscription = _ctx.SeedSubscription(PlanKeys.Business, BillingCycle.Annual);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.ToMonthly, quote.ChangeKind);
        Assert.Equal(PeriodEnd, quote.EffectiveAt);
        Assert.Equal(990m, quote.NextChargeAmount);
    }

    [Fact]
    public async Task Quote_Cancel_ShouldEndAtTheEndOfThePaidPeriod_WithASubscription()
    {
        AgentOn(PlanKeys.Business);
        var subscription = _ctx.SeedSubscription(PlanKeys.Business);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Free), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.Cancel, quote.ChangeKind);
        Assert.False(quote.ChargeNow);
        Assert.Equal(0m, quote.ListAmount);
        Assert.Equal(PeriodEnd, quote.EffectiveAt);
    }

    [Fact]
    public async Task Quote_Current_ShouldShowTheNextCharge()
    {
        AgentOn(PlanKeys.Business);
        var subscription = _ctx.SeedSubscription(PlanKeys.Business);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.Current, quote.ChangeKind);
        Assert.Equal(990m, quote.NextChargeAmount);
        Assert.Equal(new DateOnly(2026, 12, 29), quote.NextChargeDate);
        Assert.Null(quote.EffectiveAt);
    }

    [Fact]
    public async Task Quote_FromFree_ShouldBeAnUpgrade_EvenToTheLowestPaidPlan()
    {
        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Basic), BillingCycle.Monthly, null);

        Assert.Equal(PlanChangeKinds.Upgrade, quote.ChangeKind);
        Assert.True(quote.ChargeNow);
    }

    // ---------- Credito do periodo pago ----------

    [Fact]
    public async Task Quote_Upgrade_ShouldCreditTheRemainingDays_OfThePurchaseFoundByThePlanLot()
    {
        var paid = PaidPeriodOn(PlanKeys.Pro, 490m);
        // Outra compra de plano aplicada depois, sem lote em vigor: nao e a base do credito.
        SeedPaidPlanPurchase(PlanKeys.Pro, 999m, PurchaseType.Renewal, appliedAt: Now.AddDays(-1));
        var subscription = _ctx.SeedSubscription(PlanKeys.Pro);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.Upgrade, quote.ChangeKind);
        Assert.Equal(paid.AgentPurchaseId, quote.CreditPurchaseId);
        Assert.Equal(990m, quote.ListAmount);
        Assert.Equal(490m, quote.PaidAmount);
        Assert.Equal(20, quote.ProrationDays);
        Assert.Equal(30, quote.ProrationPeriodDays);
        // 490 x 20 / 30 = 326,666... -> 326,66.
        Assert.Equal(326.66m, quote.ProrationCredit);
        Assert.Equal(663.34m, quote.TotalAmount);
        Assert.False(quote.MinimumApplied);
        Assert.Null(quote.EffectiveAt);
        Assert.Equal(990m, quote.NextChargeAmount);
        // Periodo novo a partir da confirmacao (08/12): V = 07/01.
        Assert.Equal(new DateOnly(2027, 1, 7), quote.NextChargeDate);
        Assert.Equal(0m, quote.DeferredCredit);
        Assert.Equal(0m, quote.ExcessCredit);
    }

    [Fact]
    public async Task Quote_ToAnnual_ShouldDiscountTheSameCredit_FromTheAnnualTotal()
    {
        PaidPeriodOn(PlanKeys.Business, 990m);
        var subscription = _ctx.SeedSubscription(PlanKeys.Business);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Annual, subscription);

        Assert.Equal(PlanChangeKinds.ToAnnual, quote.ChangeKind);
        Assert.Equal(9504m, quote.ListAmount);
        Assert.Equal(660m, quote.ProrationCredit);
        Assert.Equal(8844m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_ShouldUseTheAnnualPeriodOf360Days_ForAnAnnualPurchase()
    {
        // Anual pago em 31/08 (V = 26/08/2027): em 08/12 (100o dia, 100 usados) restam 260 de 360 dias.
        AgentOn(PlanKeys.Business, BillingCycle.Annual);
        _ctx.Agent.PlanStartedAt = Midnight(2026, 8, 31);
        _ctx.Agent.PlanRenewsAt = Midnight(2027, 8, 27);
        var annual = SeedPaidPlanPurchase(PlanKeys.Business, 9504m, cycle: BillingCycle.Annual);
        SeedPlanLot(annual, PlanKeys.Business, Midnight(2026, 8, 31), Midnight(2026, 10, 1));
        SeedPlanLot(annual, PlanKeys.Business, Midnight(2026, 11, 29), Midnight(2026, 12, 30));
        SeedPlanLot(annual, PlanKeys.Business, Midnight(2027, 7, 28), Midnight(2027, 8, 27));
        var subscription = _ctx.SeedSubscription(PlanKeys.Business, BillingCycle.Annual);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Max), BillingCycle.Annual, subscription);

        Assert.Equal(PlanChangeKinds.Upgrade, quote.ChangeKind);
        Assert.Equal(360, quote.ProrationPeriodDays);
        Assert.Equal(260, quote.ProrationDays);
        // 9504 x 260 / 360 = 6864.
        Assert.Equal(6864m, quote.ProrationCredit);
        Assert.Equal(24000m - 6864m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_FromFree_ShouldHaveNoCredit()
    {
        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Pro), BillingCycle.Monthly, null);

        Assert.Equal(0m, quote.ProrationCredit);
        Assert.Equal(0m, quote.PaidAmount);
        Assert.Equal(0, quote.ProrationDays);
        Assert.Equal(0, quote.ProrationPeriodDays);
        Assert.Null(quote.CreditPurchaseId);
        Assert.Equal(490m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_WhenFrozen_ShouldHaveNoCredit()
    {
        // Pro vencido em 04/12 (cobertura ate 05/12 00:00), assinatura ainda ativa: conta congelada.
        AgentOn(PlanKeys.Pro);
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);
        var paid = SeedPaidPlanPurchase(PlanKeys.Pro, 490m);
        SeedPlanLot(paid, PlanKeys.Pro, Midnight(2026, 11, 5), Midnight(2026, 12, 5));
        var subscription = _ctx.SeedSubscription(PlanKeys.Pro);
        Assert.True((await _ctx.Freeze.GetAsync(_ctx.Agent)).Frozen);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.Upgrade, quote.ChangeKind);
        Assert.Equal(0m, quote.ProrationCredit);
        Assert.Equal(990m, quote.TotalAmount);
        Assert.Null(quote.CreditPurchaseId);
    }

    [Fact]
    public async Task Quote_WhenFrozen_ShouldNotCountAnAwaitingRenewal_AsCredit()
    {
        // Congelado sem renovacao vencida aplicavel: a renovacao aguardando de outra data nao entra no credito.
        AgentOn(PlanKeys.Business);
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);
        var subscription = _ctx.SeedSubscription(PlanKeys.Business, status: AgentSubscriptionStatus.Overdue);
        var deferred = SeedDeferredRenewal(PlanKeys.Pro, 490m, subscription);
        deferred.ApplyAt = Midnight(2026, 12, 20);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.BusinessBI), BillingCycle.Monthly, subscription);

        Assert.Equal(0m, quote.ProrationCredit);
        Assert.Equal(0m, quote.DeferredCredit);
        Assert.Empty(quote.DeferredPurchaseIds);
        Assert.Equal(1990m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_OnAPaidPlanWithoutPurchase_ShouldHaveNoCredit()
    {
        AgentOn(PlanKeys.Pro);
        var subscription = _ctx.SeedSubscription(PlanKeys.Pro);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Monthly, subscription);

        Assert.Equal(0m, quote.ProrationCredit);
        Assert.Equal(990m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_ShouldHaveNoCredit_WhenTheLotPurchaseIsNotPaid()
    {
        var paid = PaidPeriodOn(PlanKeys.Pro, 490m);
        _ctx.Purchases.DbStatus[paid.AgentPurchaseId] = PurchasePaymentStatus.Refunded;
        paid.PaymentStatus = PurchasePaymentStatus.Refunded;
        var subscription = _ctx.SeedSubscription(PlanKeys.Pro);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Monthly, subscription);

        Assert.Equal(0m, quote.ProrationCredit);
        Assert.Equal(990m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_Basic_WithoutLot_ShouldCreditByTheLastPurchase()
    {
        // Basic nao tem tokens, entao nao ha lote: a base e a ultima compra aplicada no mesmo plano e ciclo.
        AgentOn(PlanKeys.Basic);
        var paid = SeedPaidPlanPurchase(PlanKeys.Basic, 120m);
        var subscription = _ctx.SeedSubscription(PlanKeys.Basic);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Pro), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.Upgrade, quote.ChangeKind);
        Assert.Equal(paid.AgentPurchaseId, quote.CreditPurchaseId);
        Assert.Equal(20, quote.ProrationDays);
        // 120 x 20 / 30 = 80.
        Assert.Equal(80m, quote.ProrationCredit);
        Assert.Equal(410m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_Basic_WithoutLot_ShouldHaveNoCredit_WhenTheLastPurchaseIsOfAnotherPlan()
    {
        AgentOn(PlanKeys.Basic);
        SeedPaidPlanPurchase(PlanKeys.Pro, 490m);
        var subscription = _ctx.SeedSubscription(PlanKeys.Basic);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Pro), BillingCycle.Monthly, subscription);

        Assert.Equal(0m, quote.ProrationCredit);
        Assert.Equal(490m, quote.TotalAmount);
    }

    [Fact]
    public async Task Quote_ShouldAddAnAwaitingRenewal_InFull_ToTheCredit()
    {
        // Business em vigor (660 de credito) e o downgrade para o Pro ja pago, aguardando o vencimento (490 inteiros).
        PaidPeriodOn(PlanKeys.Business, 990m);
        var subscription = _ctx.SeedSubscription(PlanKeys.Business);
        var deferred = SeedDeferredRenewal(PlanKeys.Pro, 490m, subscription);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.BusinessBI), BillingCycle.Monthly, subscription);

        Assert.Equal(PlanChangeKinds.Upgrade, quote.ChangeKind);
        Assert.Equal(490m, quote.DeferredCredit);
        Assert.Equal(new[] { deferred.AgentPurchaseId }, quote.DeferredPurchaseIds);
        Assert.Equal(1150m, quote.ProrationCredit);
        Assert.Equal(1480m, quote.PaidAmount);
        Assert.Equal(20, quote.ProrationDays);
        Assert.Equal(840m, quote.TotalAmount);
        Assert.False(quote.MinimumApplied);
        Assert.Equal(0m, quote.ExcessCredit);
    }

    [Fact]
    public async Task Quote_ShouldKeepTheTotalAtTheMinimum_AndReportTheExcessCredit()
    {
        // Business a 450 nos cenarios: Pro em vigor (326,66) + renovacao do Basic aguardando (120) = 446,66.
        _ctx.Plans.Find(PlanKeys.Business)!.MonthlyPrice = 450;
        PaidPeriodOn(PlanKeys.Pro, 490m);
        var subscription = _ctx.SeedSubscription(PlanKeys.Pro);
        SeedDeferredRenewal(PlanKeys.Basic, 120m, subscription);

        var quote = await Sut.QuoteAsync(_ctx.Agent, Plan(PlanKeys.Business), BillingCycle.Monthly, subscription);

        Assert.Equal(446.66m, quote.ProrationCredit);
        Assert.Equal(5.00m, quote.TotalAmount);
        Assert.True(quote.MinimumApplied);
        // O que passa de (450 - 5) se perde.
        Assert.Equal(1.66m, quote.ExcessCredit);
    }

    // ---------- Previa (AgentPlanService.PreviewAsync) ----------

    [Fact]
    public async Task Preview_Upgrade_ShouldShowTheCreditAndTheTotal()
    {
        PaidPeriodOn(PlanKeys.Pro, 490m);
        _ctx.SeedSubscription(PlanKeys.Pro);

        var preview = await _ctx.PlanService.PreviewAsync(PaymentTestContext.AgentId, PaymentTestContext.OwnerId, PlanKeys.Business, "monthly");

        Assert.Equal(PlanChangeKinds.Upgrade, preview.ChangeKind);
        Assert.True(preview.ChargeNow);
        Assert.Equal(990m, preview.ListAmount);
        Assert.Equal(490m, preview.PaidAmount);
        Assert.Equal(326.66m, preview.ProrationCredit);
        Assert.Equal(20, preview.ProrationDays);
        Assert.Equal(30, preview.ProrationPeriodDays);
        Assert.Equal(663.34m, preview.TotalAmount);
        Assert.False(preview.MinimumApplied);
        Assert.Null(preview.EffectiveAt);
        Assert.Equal(990m, preview.NextChargeAmount);
        Assert.Equal(new DateOnly(2027, 1, 7), preview.NextChargeDate);
        Assert.False(preview.IsDowngrade);
    }

    [Fact]
    public async Task Preview_Downgrade_ShouldChargeNothingNow_AndShowTheEffectiveDate()
    {
        PaidPeriodOn(PlanKeys.Business, 990m);
        _ctx.SeedSubscription(PlanKeys.Business);

        var preview = await _ctx.PlanService.PreviewAsync(PaymentTestContext.AgentId, PaymentTestContext.OwnerId, PlanKeys.Pro, "monthly");

        Assert.Equal(PlanChangeKinds.Downgrade, preview.ChangeKind);
        Assert.False(preview.ChargeNow);
        Assert.Equal(0m, preview.TotalAmount);
        Assert.Equal(0m, preview.ProrationCredit);
        Assert.False(preview.MinimumApplied);
        Assert.Equal(PeriodEnd, preview.EffectiveAt);
        Assert.Equal(490m, preview.NextChargeAmount);
        Assert.Equal(new DateOnly(2026, 12, 29), preview.NextChargeDate);
        Assert.True(preview.IsDowngrade);
    }

    [Fact]
    public async Task Preview_FromFree_ShouldHaveNoCredit()
    {
        var preview = await _ctx.PlanService.PreviewAsync(PaymentTestContext.AgentId, PaymentTestContext.OwnerId, PlanKeys.Pro, "monthly");

        Assert.Equal(PlanChangeKinds.Upgrade, preview.ChangeKind);
        Assert.Equal(0m, preview.ProrationCredit);
        Assert.Equal(0m, preview.PaidAmount);
        Assert.Equal(490m, preview.TotalAmount);
    }

    [Fact]
    public async Task Preview_ShouldMatchTheQuote_WithTheMinimumApplied()
    {
        _ctx.Plans.Find(PlanKeys.Business)!.MonthlyPrice = 450;
        PaidPeriodOn(PlanKeys.Pro, 490m);
        var subscription = _ctx.SeedSubscription(PlanKeys.Pro);
        SeedDeferredRenewal(PlanKeys.Basic, 120m, subscription);

        var preview = await _ctx.PlanService.PreviewAsync(PaymentTestContext.AgentId, PaymentTestContext.OwnerId, PlanKeys.Business, "monthly");

        Assert.Equal(446.66m, preview.ProrationCredit);
        Assert.Equal(610m, preview.PaidAmount);
        Assert.Equal(5.00m, preview.TotalAmount);
        Assert.True(preview.MinimumApplied);
    }
}
