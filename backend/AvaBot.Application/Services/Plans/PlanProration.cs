namespace AvaBot.Application.Services.Plans;

/// <summary>Resultado do credito proporcional de um upgrade (feature 035, research R2).</summary>
/// <param name="Credit">Credito do periodo nao usado, truncado no centavo e nunca acima do valor pago.</param>
/// <param name="RemainingDays">Dias restantes considerados (0 a PeriodDays).</param>
/// <param name="PeriodDays">Dias do periodo pago (30 no mensal, 360 no anual).</param>
/// <param name="Total">Valor a cobrar: max(preco novo - credito, minimo de cobranca).</param>
/// <param name="MinimumApplied">O total ficou no minimo de cobranca.</param>
public sealed record PlanProrationResult(decimal Credit, int RemainingDays, int PeriodDays, decimal Total, bool MinimumApplied)
{
    /// <summary>Sem credito: o total e o preco cheio (respeitando o minimo).</summary>
    public static PlanProrationResult NoCredit(decimal newListAmount, decimal minimumCharge)
    {
        var total = Math.Max(newListAmount, minimumCharge);
        return new PlanProrationResult(0m, 0, 0, total, total > newListAmount);
    }
}

/// <summary>
/// Credito proporcional do upgrade e da troca para anual (feature 035, research R2). Funcao pura, sem relogio nem banco:
/// - credito = trunc2(valorPago x diasRestantes / diasDoPeriodo);
/// - os dias sao contados em datas de Brasilia, inteiros: o dia do inicio e o dia da troca contam como usados, mesmo
///   com minutos de uso. diasRestantes = diasDoPeriodo - (hoje - inicio + 1), no maximo 29 de 30 (359 de 360 no anual);
/// - um periodo que ainda nao comecou (renovacao paga antes) tem todos os dias restantes;
/// - o credito nunca passa do valor pago;
/// - total = max(precoNovo - credito, minimo de cobranca).
/// Ex.: Pro de R$ 199,00 no 10o dia do periodo (10 de 30 usados) = 20 restantes, credito de R$ 132,66; trocado no
/// mesmo dia da contratacao = 29 restantes, credito de R$ 192,36.
/// </summary>
public static class PlanProration
{
    public static PlanProrationResult Compute(decimal paidAmount, DateTime periodStartUtc, DateTime periodEndUtc, int periodDays,
        DateTime nowUtc, decimal newListAmount, decimal minimumCharge)
    {
        periodDays = Math.Max(1, periodDays);
        var remaining = RemainingDays(periodStartUtc, periodEndUtc, periodDays, nowUtc);
        var credit = paidAmount <= 0 || remaining <= 0
            ? 0m
            : Math.Min(paidAmount, Truncate2(paidAmount * remaining / periodDays));

        var net = newListAmount - credit;
        var total = Math.Max(net, minimumCharge);
        return new PlanProrationResult(credit, remaining, periodDays, total, total > net);
    }

    /// <summary>
    /// Dias inteiros restantes do periodo, em datas de Brasilia. Dias nunca contam de forma parcial: o dia de hoje (e o
    /// dia do inicio) contam como usados inteiros, mesmo com minutos de uso. Usados = hoje - inicio + 1; restantes =
    /// diasDoPeriodo - usados. Assim, no mensal o maximo e 29 de 30 (no anual, 359 de 360). Um periodo que ainda nao
    /// comecou (renovacao paga antes) tem todos os dias restantes.
    /// </summary>
    public static int RemainingDays(DateTime periodStartUtc, DateTime periodEndUtc, int periodDays, DateTime nowUtc)
    {
        periodDays = Math.Max(1, periodDays);
        if (periodEndUtc <= nowUtc)
            return 0;

        var today = PlanPeriod.BrasiliaDate(nowUtc);
        var startDay = PlanPeriod.BrasiliaDate(periodStartUtc);
        if (startDay > today)
            return periodDays;

        var used = today.DayNumber - startDay.DayNumber + 1;
        // Nunca alem do ultimo dia coberto (ex.: periodo encurtado).
        var untilEnd = PlanPeriod.ExpiresOn(periodEndUtc).DayNumber - today.DayNumber;
        return Math.Clamp(Math.Min(periodDays - used, untilEnd), 0, periodDays - 1);
    }

    /// <summary>Arredonda para baixo no centavo (valores positivos).</summary>
    public static decimal Truncate2(decimal value) => Math.Floor(value * 100m) / 100m;
}
