using AvaBot.Application.Services.Plans;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>
/// Feature 035 (T023, research R2): credito proporcional do upgrade. Dias em datas de Brasilia, o dia da troca conta
/// como usado, credito truncado no centavo e nunca acima do valor pago, total no minimo de cobranca.
/// </summary>
public class PlanProrationTest
{
    private const decimal Minimum = 5.00m;

    /// <summary>2026-12-08 15:00 UTC = 12:00 em Brasilia.</summary>
    private static readonly DateTime Now = new(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc);

    /// <summary>00:00 de Brasilia do dia, em UTC.</summary>
    private static DateTime Midnight(int year, int month, int day) => new(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    // Periodo mensal pago em 28/11: vence (V) em 28/12 e a cobertura vai ate 29/12 00:00 de Brasilia.
    private static readonly DateTime MonthlyStart = Midnight(2026, 11, 28);
    private static readonly DateTime MonthlyEnd = Midnight(2026, 12, 29);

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
    public void Compute_OnTheFirstDay_ShouldCreditThePaidAmount_WithoutPassingIt()
    {
        // Pago hoje (08/12): V = 07/01; o dia de hoje conta como usado e restam 30 dias.
        var result = PlanProration.Compute(199m, Midnight(2026, 12, 8), Midnight(2027, 1, 8), 30, Now, 399m, Minimum);

        Assert.Equal(30, result.RemainingDays);
        Assert.Equal(199m, result.Credit);
        Assert.Equal(200m, result.Total);
    }

    [Fact]
    public void Compute_InTheMiddleOfThePeriod_ShouldCreditHalf()
    {
        // V = 23/12: restam 15 de 30 dias.
        var result = PlanProration.Compute(490m, Midnight(2026, 11, 23), Midnight(2026, 12, 24), 30, Now, 990m, Minimum);

        Assert.Equal(15, result.RemainingDays);
        Assert.Equal(245m, result.Credit);
        Assert.Equal(745m, result.Total);
    }

    [Fact]
    public void Compute_OnTheLastDay_ShouldGiveNoCredit()
    {
        // V = 08/12 (hoje): o dia da troca conta como usado, entao nao resta nada.
        var result = PlanProration.Compute(199m, Midnight(2026, 11, 8), Midnight(2026, 12, 9), 30, Now, 399m, Minimum);

        Assert.Equal(0, result.RemainingDays);
        Assert.Equal(0m, result.Credit);
        Assert.Equal(399m, result.Total);
        Assert.False(result.MinimumApplied);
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
        // Anual pago em 30/08/2026: V = 30/08 + 360 = 25/08/2027; de 08/12 a 25/08 restam 260 dias.
        var result = PlanProration.Compute(3830.40m, Midnight(2026, 8, 30), Midnight(2027, 8, 26), 360, Now, 9504m, Minimum);

        Assert.Equal(360, result.PeriodDays);
        Assert.Equal(260, result.RemainingDays);
        // 3830,40 x 260 / 360 = 2766,40.
        Assert.Equal(2766.40m, result.Credit);
        Assert.Equal(6737.60m, result.Total);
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
        // V = hoje + remainingDays.
        var end = Midnight(2026, 12, 9).AddDays(remainingDays);
        var result = PlanProration.Compute(paid, end.AddDays(-30), end, 30, Now, 1000m, Minimum);

        Assert.Equal(remainingDays, result.RemainingDays);
        Assert.Equal(expected, result.Credit);
    }

    [Fact]
    public void Compute_ShouldNeverCreditMoreThanWasPaid_ForAPeriodThatHasNotStarted()
    {
        // Renovacao paga antes: periodo de 20/12 a 19/01 (31 dias de calendario ate V) ainda nao comecou.
        var result = PlanProration.Compute(199m, Midnight(2026, 12, 20), Midnight(2027, 1, 20), 30, Now, 399m, Minimum);

        Assert.Equal(30, result.RemainingDays);
        Assert.Equal(199m, result.Credit);
    }

    [Fact]
    public void Compute_ShouldNeverCreditMoreThanWasPaid_WhenTheEndIsBeyondThePeriodLength()
    {
        // Fim muito alem do periodo informado: os dias restantes sao limitados aos dias do periodo.
        var result = PlanProration.Compute(199m, Midnight(2026, 11, 1), Midnight(2027, 6, 1), 30, Now, 399m, Minimum);

        Assert.Equal(30, result.RemainingDays);
        Assert.Equal(199m, result.Credit);
        Assert.True(result.Credit <= 199m);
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
        // 199 x 30/30 = 199 de credito contra um preco de 202: liquido de 3,00, abaixo de 5,00.
        var result = PlanProration.Compute(199m, Midnight(2026, 12, 8), Midnight(2027, 1, 8), 30, Now, 202m, Minimum);

        Assert.Equal(199m, result.Credit);
        Assert.Equal(5.00m, result.Total);
        Assert.True(result.MinimumApplied);
    }

    [Fact]
    public void Compute_ShouldNotFlagTheMinimum_WhenTheNetIsExactlyTheMinimum()
    {
        var result = PlanProration.Compute(199m, Midnight(2026, 12, 8), Midnight(2027, 1, 8), 30, Now, 204m, Minimum);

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
