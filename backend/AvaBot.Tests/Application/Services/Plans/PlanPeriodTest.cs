using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>
/// Feature 033 (T014, research R2): periodo do plano em dias de Brasilia (UTC-3).
/// - S (inicio) = data da confirmacao; pago em dia ou antecipado, sem ser substituicao: S = vencimento atual;
/// - V (vencimento) = S + 30 dias (anual: + 360); plan_renews_at = V + 1 dia, a 00:00 de Brasilia;
/// - o lote novo de uma renovacao em dia comeca no fim da cobertura atual (sem sobrepor lotes).
/// </summary>
public class PlanPeriodTest
{
    private static readonly PaymentsSettings Settings = new();

    /// <summary>Instante UTC de uma data e hora de Brasilia (UTC-3, sem horario de verao).</summary>
    private static DateTime Brt(int year, int month, int day, int hour = 0, int minute = 0) =>
        new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc).AddHours(3);

    /// <summary>00:00 de Brasilia do dia, em UTC.</summary>
    private static DateTime Midnight(int year, int month, int day) => Brt(year, month, day);

    private static PlanPeriodResult Compute(DateTime confirmedAtUtc, DateTime? paidUntilUtc = null,
        BillingCycle cycle = BillingCycle.Monthly, bool isReplacement = false, PaymentsSettings? settings = null) =>
        PlanPeriod.Compute(confirmedAtUtc, paidUntilUtc, cycle, isReplacement, settings ?? Settings);

    // ---------- Primeiro pagamento ----------

    [Fact]
    public void Compute_ShouldCoverThirtyDays_FromTheConfirmationDate()
    {
        // 09/12 as 12:00 de Brasilia -> vence 08/01, cobertura ate 09/01 00:00.
        var period = Compute(Brt(2026, 12, 9, 12));

        Assert.Equal(Midnight(2026, 12, 9), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 1, 8), period.DueDate);
        Assert.Equal(Midnight(2027, 1, 9), period.EndUtc);
        var only = Assert.Single(period.SubPeriods);
        Assert.Equal(Midnight(2026, 12, 9), only.StartUtc);
        Assert.Equal(Midnight(2027, 1, 9), only.EndUtc);
        Assert.Equal(new DateOnly(2027, 1, 8), only.DueDate);
    }

    [Fact]
    public void Compute_ShouldReturnUtcInstants_AtMidnightInBrasilia()
    {
        var period = Compute(Brt(2026, 12, 9, 12));

        Assert.Equal(DateTimeKind.Utc, period.StartUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, period.EndUtc.Kind);
        Assert.Equal(new DateTime(2026, 12, 9, 3, 0, 0, DateTimeKind.Utc), period.StartUtc);
        Assert.Equal(new DateTime(2027, 1, 9, 3, 0, 0, DateTimeKind.Utc), period.EndUtc);
    }

    [Fact]
    public void Compute_ShouldIgnoreACoverageThatAlreadyEnded()
    {
        // Pago atrasado em 12/01 (a cobertura acabou em 09/01 00:00) -> V = 11/02.
        var period = Compute(Brt(2027, 1, 12, 10), paidUntilUtc: Midnight(2027, 1, 9));

        Assert.Equal(Midnight(2027, 1, 12), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 2, 11), period.DueDate);
        Assert.Equal(Midnight(2027, 2, 12), period.EndUtc);
        Assert.Equal(Midnight(2027, 1, 12), Assert.Single(period.SubPeriods).StartUtc);
    }

    [Fact]
    public void Compute_ShouldStartOnTheConfirmation_WhenPaidExactlyWhenTheCoverageEnds()
    {
        // 09/01 00:00 em ponto: a cobertura ja acabou (plan_renews_at <= agora).
        var period = Compute(Midnight(2027, 1, 9), paidUntilUtc: Midnight(2027, 1, 9));

        Assert.Equal(Midnight(2027, 1, 9), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 2, 8), period.DueDate);
    }

    // ---------- Renovacao em dia e antecipada ----------

    [Fact]
    public void Compute_ShouldGlueTheNewPeriod_WhenRenewedOnTime()
    {
        // Periodo atual: 09/12 a 08/01 (cobertura ate 09/01 00:00). Renovado em 05/01 -> S = 08/01, V = 07/02.
        var period = Compute(Brt(2027, 1, 5, 9), paidUntilUtc: Midnight(2027, 1, 9));

        Assert.Equal(Midnight(2027, 1, 8), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 2, 7), period.DueDate);
        Assert.Equal(Midnight(2027, 2, 8), period.EndUtc);
        // O lote novo so libera quando o anterior expira (09/01 00:00).
        var lot = Assert.Single(period.SubPeriods);
        Assert.Equal(Midnight(2027, 1, 9), lot.StartUtc);
        Assert.Equal(Midnight(2027, 2, 8), lot.EndUtc);
    }

    [Fact]
    public void Compute_ShouldGlueTheNewPeriod_WhenPaidOnTheLastMinuteOfTheDueDate()
    {
        // 08/01 23:59 de Brasilia ainda esta coberto.
        var period = Compute(Brt(2027, 1, 8, 23, 59), paidUntilUtc: Midnight(2027, 1, 9));

        Assert.Equal(Midnight(2027, 1, 8), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 2, 7), period.DueDate);
    }

    [Fact]
    public void Compute_ShouldGlueTheNewPeriod_WhenPaidWeeksInAdvance()
    {
        var period = Compute(Brt(2026, 12, 12, 8), paidUntilUtc: Midnight(2027, 1, 9));

        Assert.Equal(Midnight(2027, 1, 8), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 2, 7), period.DueDate);
        Assert.Equal(Midnight(2027, 1, 9), Assert.Single(period.SubPeriods).StartUtc);
    }

    [Fact]
    public void Compute_ShouldChainRenewals_WithoutGapsOrOverlaps()
    {
        var first = Compute(Brt(2026, 12, 9, 12));
        var second = Compute(Brt(2027, 1, 7, 12), paidUntilUtc: first.EndUtc);
        var third = Compute(Brt(2027, 2, 6, 12), paidUntilUtc: second.EndUtc);

        Assert.Equal(first.EndUtc, second.SubPeriods[0].StartUtc);
        Assert.Equal(second.EndUtc, third.SubPeriods[0].StartUtc);
        Assert.Equal(new DateOnly(2027, 1, 8), first.DueDate);
        Assert.Equal(new DateOnly(2027, 2, 7), second.DueDate);
        Assert.Equal(new DateOnly(2027, 3, 9), third.DueDate);
    }

    // ---------- Substituicao (upgrade e troca de mensal para anual) ----------

    [Fact]
    public void Compute_ShouldStartOnTheConfirmation_ForAnUpgrade_EvenWithCoverageLeft()
    {
        var period = Compute(Brt(2026, 12, 20, 15), paidUntilUtc: Midnight(2027, 1, 9), isReplacement: true);

        Assert.Equal(Midnight(2026, 12, 20), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 1, 19), period.DueDate);
        Assert.Equal(Midnight(2027, 1, 20), period.EndUtc);
        Assert.Equal(Midnight(2026, 12, 20), Assert.Single(period.SubPeriods).StartUtc);
    }

    // ---------- Anual ----------

    [Fact]
    public void Compute_Annual_ShouldHaveTwelveContiguousSubPeriods_AndEndAfter360Days()
    {
        // Anual a partir de 09/12/2026 -> V = 04/12/2027.
        var period = Compute(Brt(2026, 12, 9, 12), cycle: BillingCycle.Annual);

        Assert.Equal(Midnight(2026, 12, 9), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 12, 4), period.DueDate);
        Assert.Equal(Midnight(2027, 12, 5), period.EndUtc);
        Assert.Equal(12, period.SubPeriods.Count);

        Assert.Equal(Midnight(2026, 12, 9), period.SubPeriods[0].StartUtc);
        Assert.Equal(new DateOnly(2027, 1, 8), period.SubPeriods[0].DueDate);
        Assert.Equal(new DateOnly(2027, 2, 7), period.SubPeriods[1].DueDate);
        Assert.Equal(new DateOnly(2027, 12, 4), period.SubPeriods[11].DueDate);
        for (var k = 1; k < period.SubPeriods.Count; k++)
            Assert.Equal(period.SubPeriods[k - 1].EndUtc, period.SubPeriods[k].StartUtc);
        for (var k = 0; k < period.SubPeriods.Count; k++)
        {
            var due = new DateOnly(2026, 12, 9).AddDays(30 * (k + 1));
            Assert.Equal(due, period.SubPeriods[k].DueDate);
            Assert.Equal(Midnight(due.Year, due.Month, due.Day).AddDays(1), period.SubPeriods[k].EndUtc);
        }
        Assert.Equal(period.EndUtc, period.SubPeriods[^1].EndUtc);
    }

    [Fact]
    public void Compute_Annual_RenewedOnTime_ShouldStartTheFirstLotAtTheEndOfTheCoverage()
    {
        var period = Compute(Brt(2027, 12, 1, 10), paidUntilUtc: Midnight(2027, 12, 5), cycle: BillingCycle.Annual);

        Assert.Equal(Midnight(2027, 12, 4), period.StartUtc);
        Assert.Equal(new DateOnly(2028, 11, 28), period.DueDate);
        Assert.Equal(12, period.SubPeriods.Count);
        Assert.Equal(Midnight(2027, 12, 5), period.SubPeriods[0].StartUtc);
        Assert.Equal(new DateOnly(2028, 1, 3), period.SubPeriods[0].DueDate);
    }

    [Fact]
    public void Compute_ShouldFollowTheConfiguredDaysAndPeriods()
    {
        var settings = new PaymentsSettings { PlanPeriodDays = 15, AnnualPeriods = 3 };

        var period = Compute(Brt(2026, 12, 9, 12), cycle: BillingCycle.Annual, settings: settings);

        Assert.Equal(3, period.SubPeriods.Count);
        Assert.Equal(new DateOnly(2026, 12, 24), period.SubPeriods[0].DueDate);
        Assert.Equal(new DateOnly(2027, 1, 23), period.DueDate);
    }

    // ---------- Virada de ano e meia-noite de Brasilia ----------

    [Fact]
    public void Compute_ShouldUseTheBrasiliaDate_WhenConfirmedLateInTheNight()
    {
        // 02/12 02:30 UTC = 01/12 23:30 em Brasilia: o periodo comeca em 01/12 e vence em 31/12.
        var period = Compute(new DateTime(2026, 12, 2, 2, 30, 0, DateTimeKind.Utc));

        Assert.Equal(Midnight(2026, 12, 1), period.StartUtc);
        Assert.Equal(new DateOnly(2026, 12, 31), period.DueDate);
        Assert.Equal(new DateTime(2027, 1, 1, 3, 0, 0, DateTimeKind.Utc), period.EndUtc);
    }

    [Theory]
    [InlineData("2026-12-09T02:59:59Z", "2026-12-08", "2027-01-07")]
    [InlineData("2026-12-09T03:00:00Z", "2026-12-09", "2027-01-08")]
    [InlineData("2027-01-01T02:30:00Z", "2026-12-31", "2027-01-30")] // 31/12 23:30 em Brasilia
    [InlineData("2027-01-01T03:00:00Z", "2027-01-01", "2027-01-31")]
    [InlineData("2026-12-15T12:00:00Z", "2026-12-15", "2027-01-14")] // virada de ano dentro do periodo
    [InlineData("2028-02-10T12:00:00Z", "2028-02-10", "2028-03-11")] // fevereiro bissexto
    public void Compute_ShouldCountDaysInBrasilia_AcrossMidnightAndYearTurnover(string confirmedUtc, string start, string due)
    {
        var confirmed = DateTime.Parse(confirmedUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal);

        var period = Compute(confirmed);

        var startDate = DateOnly.Parse(start);
        Assert.Equal(Midnight(startDate.Year, startDate.Month, startDate.Day), period.StartUtc);
        Assert.Equal(DateOnly.Parse(due), period.DueDate);
        Assert.Equal(DateOnly.Parse(due), PlanPeriod.ExpiresOn(period.EndUtc));
    }

    [Fact]
    public void Compute_ShouldTreatAnUnspecifiedKindAsUtc()
    {
        var unspecified = DateTime.SpecifyKind(new DateTime(2026, 12, 9, 15, 0, 0), DateTimeKind.Unspecified);

        var period = Compute(unspecified);

        Assert.Equal(Midnight(2026, 12, 9), period.StartUtc);
        Assert.Equal(new DateOnly(2027, 1, 8), period.DueDate);
    }

    // ---------- Helpers ----------

    [Theory]
    [InlineData("2027-01-09T03:00:00Z", "2027-01-08")] // 09/01 00:00 em Brasilia -> vence 08/01
    [InlineData("2027-01-09T03:00:01Z", "2027-01-09")]
    [InlineData("2027-01-09T15:00:00Z", "2027-01-09")]
    [InlineData("2027-01-01T03:00:00Z", "2026-12-31")] // virada de ano
    public void ExpiresOn_ShouldBeTheLastCoveredDayInBrasilia(string paidUntilUtc, string expected)
    {
        var paidUntil = DateTime.Parse(paidUntilUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal);

        Assert.Equal(DateOnly.Parse(expected), PlanPeriod.ExpiresOn(paidUntil));
        Assert.Equal(DateOnly.Parse(expected), PlanPeriod.NextDueDate(paidUntil));
    }

    [Fact]
    public void ExpiresOn_ShouldNotOverflow_WithoutADate()
    {
        Assert.Equal(DateOnly.MinValue, PlanPeriod.ExpiresOn(DateTime.MinValue));
        Assert.Equal(DateOnly.MinValue, PlanPeriod.ExpiresOn(default));
    }

    [Fact]
    public void MidnightUtc_AndBrasiliaDate_ShouldRoundTrip()
    {
        var date = new DateOnly(2027, 1, 1);

        var midnight = PlanPeriod.MidnightUtc(date);

        Assert.Equal(new DateTime(2027, 1, 1, 3, 0, 0, DateTimeKind.Utc), midnight);
        Assert.Equal(DateTimeKind.Utc, midnight.Kind);
        Assert.Equal(date, PlanPeriod.BrasiliaDate(midnight));
        Assert.Equal(new DateOnly(2026, 12, 31), PlanPeriod.BrasiliaDate(midnight.AddTicks(-1)));
    }
}
