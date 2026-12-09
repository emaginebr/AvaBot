using AvaBot.Application.Services.Plans;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>
/// Feature 035 (T023, research R2): credito proporcional do upgrade. Dias inteiros em datas de Brasilia: o dia do
/// inicio e o dia da troca contam como usados (usados = hoje - inicio + 1), no maximo 29 de 30 (359 de 360 no anual),
/// periodo nao comecado com todos os dias restantes, credito truncado no centavo e total no minimo de cobranca.
/// </summary>
public class PlanProrationTest
{
    private const decimal Minimum = 5.00m;

    /// <summary>2026-12-08 15:00 UTC = 12:00 em Brasilia.</summary>
    private static readonly DateTime Now = new(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc);

    /// <summary>00:00 de Brasilia do dia, em UTC.</summary>
    private static DateTime Midnight(int year, int month, int day) => new(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>Fim da cobertura de um periodo como o PlanPeriod abre: V = S + dias, cobertura ate V + 1 as 00:00.</summary>
    private static DateTime EndOf(DateTime start, int periodDays) => start.AddDays(periodDays + 1);

    // Periodo mensal pago em 29/11: V = 29/12, cobertura ate 30/12 00:00. Em 08/12 e o 10o dia: 10 usados, 20 restantes.
    private static readonly DateTime MonthlyStart = Midnight(2026, 11, 29);
    private static readonly DateTime MonthlyEnd = EndOf(MonthlyStart, 30);

    [Fact]
    public void Compute_ShouldGiveTheSpecExample_ProOf199With20Of30DaysLeft()
    {
        var result = PlanProration.Compute(199m, MonthlyStart, MonthlyEnd, 30, Now, 399m, Minimum);

        Assert.Equal(20, result.RemainingDays);
        Assert.Equal(30, result.PeriodDays);
        // 199 x 20 / 30 = 132,666... -> truncado: 132,66 (nao 132,67).
        Assert.Equal(132.66m, result.Credit);
        Assert.Equal(266.34m, result.Total);
        Assert.False(result.MinimumApplied);
    }

    [Fact]
    public void Compute_OnTheFirstDay_ShouldGive29Of30_NeverTheFullCredit()
    {
        // Contratado hoje (08/12): o dia de hoje conta como usado inteiro, entao restam 29 de 30.
        var start = Midnight(2026, 12, 8);
        var result = PlanProration.Compute(199m, start, EndOf(start, 30), 30, Now, 399m, Minimum);

        Assert.Equal(29, result.RemainingDays);
        // 199 x 29 / 30 = 192,366... -> 192,36.
        Assert.Equal(192.36m, result.Credit);
        Assert.True(result.Credit < 199m);
        Assert.Equal(206.64m, result.Total);
    }

    [Theory]
    [InlineData(true)]   // inicio a 00:00 de Brasilia, como o PlanPeriod grava
    [InlineData(false)]  // inicio no instante exato da contratacao
    public void Compute_TenMinutesAfterTheContract_ShouldGive29Days(bool startAtMidnight)
    {
        var contractedAt = Now;
        var start = startAtMidnight ? PlanPeriod.MidnightUtc(PlanPeriod.BrasiliaDate(contractedAt)) : contractedAt;
        var end = EndOf(PlanPeriod.MidnightUtc(PlanPeriod.BrasiliaDate(contractedAt)), 30);

        var result = PlanProration.Compute(199m, start, end, 30, contractedAt.AddMinutes(10), 399m, Minimum);

        Assert.Equal(29, result.RemainingDays);
        Assert.Equal(192.36m, result.Credit);
    }

    [Fact]
    public void Compute_InTheMiddleOfThePeriod_ShouldCreditHalf()
    {
        // Pago em 24/11: em 08/12 sao 15 usados, restam 15 de 30.
        var start = Midnight(2026, 11, 24);
        var result = PlanProration.Compute(490m, start, EndOf(start, 30), 30, Now, 990m, Minimum);

        Assert.Equal(15, result.RemainingDays);
        Assert.Equal(245m, result.Credit);
        Assert.Equal(745m, result.Total);
    }

    [Fact]
    public void Compute_OnTheLastDay_ShouldGiveNoCredit()
    {
        // V = 08/12 (hoje): o ultimo dia coberto e o dia da troca, entao nao resta nada.
        var result = PlanProration.Compute(199m, Midnight(2026, 11, 8), Midnight(2026, 12, 9), 30, Now, 399m, Minimum);

        Assert.Equal(0, result.RemainingDays);
        Assert.Equal(0m, result.Credit);
        Assert.Equal(399m, result.Total);
        Assert.False(result.MinimumApplied);
    }

    [Fact]
    public void Compute_OnThe30thDay_ShouldGiveNoCredit()
    {
        // Pago em 09/11: em 08/12 os 30 dias foram usados (V = 09/12 ainda esta coberto, mas o mensal e de 30 dias).
        var start = Midnight(2026, 11, 9);
        var result = PlanProration.Compute(199m, start, EndOf(start, 30), 30, Now, 399m, Minimum);

        Assert.Equal(0, result.RemainingDays);
        Assert.Equal(0m, result.Credit);
    }

    [Fact]
    public void Compute_OnThe29thDay_ShouldGiveOneDay()
    {
        var start = Midnight(2026, 11, 10);
        var result = PlanProration.Compute(199m, start, EndOf(start, 30), 30, Now, 399m, Minimum);

        Assert.Equal(1, result.RemainingDays);
        // 199 x 1 / 30 = 6,633... -> 6,63.
        Assert.Equal(6.63m, result.Credit);
    }

    [Fact]
    public void Compute_AfterTheEndOfThePeriod_ShouldGiveNoCredit()
    {
        var result = PlanProration.Compute(199m, Midnight(2026, 11, 1), Midnight(2026, 12, 2), 30, Now, 399m, Minimum);

        Assert.Equal(0, result.RemainingDays);
        Assert.Equal(0m, result.Credit);
        Assert.Equal(399m, result.Total);
    }

    [Fact]
    public void Compute_Annual_ShouldUse360Days()
    {
        // Anual pago em 31/08/2026 (V = 26/08/2027): em 08/12 sao 100 usados, restam 260 de 360.
        var start = Midnight(2026, 8, 31);
        var result = PlanProration.Compute(3830.40m, start, EndOf(start, 360), 360, Now, 9504m, Minimum);

        Assert.Equal(360, result.PeriodDays);
        Assert.Equal(260, result.RemainingDays);
        // 3830,40 x 260 / 360 = 2766,40.
        Assert.Equal(2766.40m, result.Credit);
        Assert.Equal(6737.60m, result.Total);
    }

    [Fact]
    public void Compute_AnnualOnTheFirstDay_ShouldGive359Of360()
    {
        var start = Midnight(2026, 12, 8);
        var result = PlanProration.Compute(3830.40m, start, EndOf(start, 360), 360, Now, 9504m, Minimum);

        Assert.Equal(359, result.RemainingDays);
        // 3830,40 x 359 / 360 = 3819,76.
        Assert.Equal(3819.76m, result.Credit);
        Assert.True(result.Credit < 3830.40m);
    }

    [Theory]
    [InlineData(100, 10, 33.33)]   // 33,333...
    [InlineData(199, 20, 132.66)]  // 132,666...
    [InlineData(490, 20, 326.66)]  // 326,666...
    [InlineData(0.10, 1, 0.00)]    // 0,00333... some no centavo
    public void Compute_ShouldTruncateToTheCent(double paidValue, int remainingDays, double expectedValue)
    {
        var paid = (decimal)paidValue;
        var expected = (decimal)expectedValue;
        // usados = 30 - restantes, entao o inicio e hoje - (29 - restantes) dias.
        var start = Midnight(2026, 12, 8).AddDays(-(29 - remainingDays));
        var result = PlanProration.Compute(paid, start, EndOf(start, 30), 30, Now, 1000m, Minimum);

        Assert.Equal(remainingDays, result.RemainingDays);
        Assert.Equal(expected, result.Credit);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(360)]
    public void Compute_ForAPeriodThatHasNotStarted_ShouldKeepAllTheDays_WithoutCreditingMoreThanWasPaid(int periodDays)
    {
        // Renovacao paga antes: periodo a partir de 20/12 ainda nao comecou.
        var start = Midnight(2026, 12, 20);
        var result = PlanProration.Compute(199m, start, EndOf(start, periodDays), periodDays, Now, 399m, Minimum);

        Assert.Equal(periodDays, result.RemainingDays);
        Assert.Equal(199m, result.Credit);
    }

    [Fact]
    public void Compute_ShouldCountFromTheStart_WhenTheEndIsBeyondThePeriodLength()
    {
        // Fim muito alem do periodo informado: os dias contam do inicio e ficam limitados a 29 de 30.
        var result = PlanProration.Compute(199m, MonthlyStart, Midnight(2027, 6, 1), 30, Now, 399m, Minimum);

        Assert.Equal(20, result.RemainingDays);
        Assert.Equal(132.66m, result.Credit);
    }

    [Fact]
    public void Compute_ShouldNeverGoBeyondTheLastCoveredDay_WhenThePeriodWasShortened()
    {
        // Comecou em 29/11 (20 restantes pela conta), mas a cobertura vai so ate 11/12 00:00: V = 10/12, restam 2.
        var result = PlanProration.Compute(199m, MonthlyStart, Midnight(2026, 12, 11), 30, Now, 399m, Minimum);

        Assert.Equal(2, result.RemainingDays);
        // 199 x 2 / 30 = 13,266... -> 13,26.
        Assert.Equal(13.26m, result.Credit);
    }

    [Fact]
    public void Compute_ShouldGiveNoCredit_WithoutAPaidAmount()
    {
        var result = PlanProration.Compute(0m, MonthlyStart, MonthlyEnd, 30, Now, 399m, Minimum);

        Assert.Equal(0m, result.Credit);
        Assert.Equal(399m, result.Total);
    }

    [Fact]
    public void Compute_ShouldKeepTheTotalAtTheMinimum_WhenTheCreditCoversThePrice()
    {
        // Business de 990 com 20 de 30 dias = 660 de credito; o Pro de 199 ficaria negativo.
        var result = PlanProration.Compute(990m, MonthlyStart, MonthlyEnd, 30, Now, 199m, Minimum);

        Assert.Equal(660m, result.Credit);
        Assert.Equal(5.00m, result.Total);
        Assert.True(result.MinimumApplied);
    }

    [Fact]
    public void Compute_ShouldKeepTheTotalAtTheMinimum_WhenTheNetIsBelowIt()
    {
        // Primeiro dia: 199 x 29/30 = 192,36 de credito contra um preco de 196: liquido de 3,64, abaixo de 5,00.
        var result = PlanProration.Compute(199m, Midnight(2026, 12, 8), Midnight(2027, 1, 8), 30, Now, 196m, Minimum);

        Assert.Equal(192.36m, result.Credit);
        Assert.Equal(5.00m, result.Total);
        Assert.True(result.MinimumApplied);
    }

    [Fact]
    public void Compute_ShouldNotFlagTheMinimum_WhenTheNetIsExactlyTheMinimum()
    {
        // 197,36 - 192,36 = 5,00: exatamente o minimo.
        var result = PlanProration.Compute(199m, Midnight(2026, 12, 8), Midnight(2027, 1, 8), 30, Now, 197.36m, Minimum);

        Assert.Equal(5.00m, result.Total);
        Assert.False(result.MinimumApplied);
    }

    [Theory]
    [InlineData(399, 399, false)]
    [InlineData(3, 5, true)]
    public void NoCredit_ShouldChargeTheFullPrice_RespectingTheMinimum(int list, int total, bool minimumApplied)
    {
        var result = PlanProrationResult.NoCredit(list, Minimum);

        Assert.Equal(0m, result.Credit);
        Assert.Equal(0, result.RemainingDays);
        Assert.Equal((decimal)total, result.Total);
        Assert.Equal(minimumApplied, result.MinimumApplied);
    }

    [Theory]
    [InlineData("132.669", "132.66")]
    [InlineData("132.661", "132.66")]
    [InlineData("10", "10")]
    [InlineData("0.009", "0")]
    public void Truncate2_ShouldRoundDownToTheCent(string value, string expected)
    {
        var parsed = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), PlanProration.Truncate2(parsed));
    }
}
