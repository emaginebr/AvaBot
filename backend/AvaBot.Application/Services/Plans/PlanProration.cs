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
/// - os dias sao contados em datas de Brasilia, e o dia da troca conta como usado: diasRestantes = V - hoje, onde V e o
///   ultimo dia coberto (PlanPeriod.ExpiresOn do fim do periodo). Um periodo que ainda nao comecou (renovacao paga
///   antes) conta a partir do dia anterior ao inicio;
/// - diasRestantes fica entre 0 e diasDoPeriodo, entao o credito nunca passa do valor pago;
/// - total = max(precoNovo - credito, minimo de cobranca).
/// Ex.: Pro de R$ 199,00 pago ha 10 dos 30 dias = 20 dias restantes, credito de R$ 132,66.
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

    /// <summary>Dias inteiros restantes do periodo, em datas de Brasilia, com o dia de hoje contado como usado.</summary>
    public static int RemainingDays(DateTime periodStartUtc, DateTime periodEndUtc, int periodDays, DateTime nowUtc)
    {
        if (periodEndUtc <= nowUtc)
            return 0;

        var lastCoveredDay = PlanPeriod.ExpiresOn(periodEndUtc);
        var today = PlanPeriod.BrasiliaDate(nowUtc);
        // Periodo que ainda nao comecou: todos os dias dele restam.
        var startDay = PlanPeriod.BrasiliaDate(periodStartUtc);
        var usedUntil = startDay > today ? startDay.AddDays(-1) : today;

        var remaining = lastCoveredDay.DayNumber - usedUntil.DayNumber;
        return Math.Clamp(remaining, 0, Math.Max(1, periodDays));
    }

    /// <summary>Arredonda para baixo no centavo (valores positivos).</summary>
    public static decimal Truncate2(decimal value) => Math.Floor(value * 100m) / 100m;
}
