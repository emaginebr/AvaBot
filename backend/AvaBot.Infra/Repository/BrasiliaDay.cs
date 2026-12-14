namespace AvaBot.Infra.Repository;

/// <summary>Feature 040: dia do calendario de Brasilia (teto diario e e-mails unicos por dia).</summary>
public static class BrasiliaDay
{
    public static DateOnly For(DateTime utcNow) =>
        DateOnly.FromDateTime(utcNow.AddHours(AiUsageRepository.BrasiliaOffsetHours));

    /// <summary>Proxima meia-noite de Brasilia, em UTC (quando o teto diario reabre).</summary>
    public static DateTime NextMidnightUtc(DateTime utcNow) =>
        For(utcNow).AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-AiUsageRepository.BrasiliaOffsetHours);
}
