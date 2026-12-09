using AvaBot.Application.Services.Email;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Um subperiodo do plano (o anual tem 12): o lote de tokens dele vale de StartUtc a EndUtc (UTC, a 00:00 de Brasilia).
/// DueDate e o vencimento (V) do subperiodo: o ultimo dia coberto.
/// </summary>
public sealed record PlanSubPeriod(DateTime StartUtc, DateTime EndUtc, DateOnly DueDate);

/// <summary>
/// Periodo pago aberto por uma confirmacao: inicio (S, 00:00 de Brasilia, em UTC), vencimento (V, ultimo dia coberto),
/// fim da cobertura (plan_renews_at = V + 1 dia, 00:00 de Brasilia, em UTC) e subperiodos.
/// </summary>
public sealed record PlanPeriodResult(DateTime StartUtc, DateTime EndUtc, DateOnly DueDate, IReadOnlyList<PlanSubPeriod> SubPeriods);

/// <summary>
/// Periodo do plano em dias de Brasilia (feature 033, research R2). Funcao pura, sem relogio nem banco:
/// - S (inicio) e a data da confirmacao do pagamento em Brasilia;
/// - pagamento antecipado ou em dia (confirmado antes de currentPaidUntil) e que nao e substituicao comeca no
///   vencimento do periodo atual: S = currentPaidUntil - 1 dia;
/// - upgrade e troca de mensal para anual (isReplacement) comecam sempre na confirmacao;
/// - V (vencimento) = S + PlanPeriodDays (o anual: S + PlanPeriodDays x AnnualPeriods) e o plano vale ate o fim do dia V:
///   plan_renews_at = V + 1 dia, a 00:00 de Brasilia. "Vence em" e a proxima cobranca no Asaas mostram V;
/// - subperiodo k (1..n) vence em S + PlanPeriodDays x k e o lote dele expira a 00:00 do dia seguinte. O lote 1 comeca
///   em max(S, currentPaidUntil) quando ha cobertura vigente e nao e substituicao (sem sobrepor ao lote anterior); o
///   lote k comeca onde o k-1 expira.
/// Ex.: 09/12 -> V = 08/01; pago atrasado em 12/01 -> V = 11/02; renovado em dia -> S = 08/01, V = 07/02.
/// </summary>
public static class PlanPeriod
{
    public static PlanPeriodResult Compute(DateTime confirmedAtUtc, DateTime? currentPaidUntilUtc, BillingCycle cycle,
        bool isReplacement, PaymentsSettings settings)
    {
        var days = Math.Max(1, settings.PlanPeriodDays);
        var periods = cycle == BillingCycle.Annual ? Math.Max(1, settings.AnnualPeriods) : 1;

        var confirmedAt = AsUtc(confirmedAtUtc);
        var startDate = BrasiliaDate(confirmedAt);
        DateTime? coverageUntil = null;
        if (!isReplacement && currentPaidUntilUtc is { } paidUntil && AsUtc(paidUntil) > confirmedAt)
        {
            coverageUntil = AsUtc(paidUntil);
            startDate = ExpiresOn(coverageUntil.Value);
        }

        var startUtc = MidnightUtc(startDate);
        var lotStart = coverageUntil is { } until && until > startUtc ? until : startUtc;

        var subPeriods = new List<PlanSubPeriod>(periods);
        for (var k = 1; k <= periods; k++)
        {
            var due = startDate.AddDays(days * k);
            var lotEnd = MidnightUtc(due.AddDays(1));
            subPeriods.Add(new PlanSubPeriod(lotStart, lotEnd, due));
            lotStart = lotEnd;
        }

        return new PlanPeriodResult(startUtc, subPeriods[^1].EndUtc, subPeriods[^1].DueDate, subPeriods);
    }

    /// <summary>Vencimento exibido (V): o ultimo dia coberto, ou seja, o dia anterior a plan_renews_at em Brasilia.</summary>
    public static DateOnly ExpiresOn(DateTime paidUntilUtc) =>
        paidUntilUtc <= DateTime.MinValue.AddDays(1) // data nao preenchida: nao estoura o calculo
            ? DateOnly.MinValue
            : BrasiliaDate(AsUtc(paidUntilUtc).AddSeconds(-1));

    /// <summary>Vencimento da proxima cobranca no Asaas: V (igual a ExpiresOn do fim da cobertura).</summary>
    public static DateOnly NextDueDate(DateTime endUtc) => ExpiresOn(endUtc);

    /// <summary>Data de Brasilia de um instante UTC.</summary>
    public static DateOnly BrasiliaDate(DateTime utc) => DateOnly.FromDateTime(EmailFormatting.ToBrasilia(AsUtc(utc)));

    /// <summary>00:00 de Brasilia da data, em UTC.</summary>
    public static DateTime MidnightUtc(DateOnly date) =>
        DateTime.SpecifyKind(EmailFormatting.FromBrasilia(date.ToDateTime(TimeOnly.MinValue)), DateTimeKind.Utc);

    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
