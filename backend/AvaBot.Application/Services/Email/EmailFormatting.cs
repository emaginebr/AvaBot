using System.Globalization;

namespace AvaBot.Application.Services.Email;

/// <summary>Formatos usados nos emails: datas em pt-BR no fuso de Sao Paulo e email mascarado no log.</summary>
public static class EmailFormatting
{
    public const string TimeZoneId = "America/Sao_Paulo";
    private const string WindowsTimeZoneId = "E. South America Standard Time";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Lazy<TimeZoneInfo> Zone = new(ResolveZone);

    /// <summary>06/12/2026 às 14:30, no horario de Brasilia.</summary>
    public static string FormatDateTime(DateTime utc)
    {
        var asUtc = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(asUtc, Zone.Value);
        return local.ToString("dd/MM/yyyy 'às' HH:mm", PtBr);
    }

    /// <summary>08/12/2026 15:30, no horario de Brasilia (feature 032, paymentNote).</summary>
    public static string FormatDateTimeCompact(DateTime utc) => ToBrasilia(utc).ToString("dd/MM/yyyy HH:mm", PtBr);

    /// <summary>Data e hora de Brasilia de um instante UTC (feature 032: vencimentos).</summary>
    public static DateTime ToBrasilia(DateTime utc)
    {
        var asUtc = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(asUtc, Zone.Value);
    }

    /// <summary>Instante UTC de uma data e hora de Brasilia (feature 032: validade do PIX vinda do Asaas).</summary>
    public static DateTime FromBrasilia(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, Zone.Value);
    }

    /// <summary>R$ 1.234,00 (feature 031).</summary>
    public static string FormatMoney(decimal amount) => "R$ " + amount.ToString("N2", PtBr);

    /// <summary>5.000.000, com separador de milhar pt-BR (feature 031).</summary>
    public static string FormatNumber(long value) => value.ToString("N0", PtBr);

    /// <summary>20 ou 12,5: percentual sem casas desnecessarias.</summary>
    public static string FormatPercent(decimal value) => value.ToString("0.##", PtBr);

    /// <summary>"A", "A e B", "A, B e C".</summary>
    public static string JoinList(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " e " + items[^1]
    };

    /// <summary>r***@dominio.com: para logs, quando nao ha id de usuario.</summary>
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "(vazio)";
        var at = email.IndexOf('@');
        if (at <= 0)
            return "***";
        return email[0] + "***" + email[at..];
    }

    private static TimeZoneInfo ResolveZone()
    {
        foreach (var id in new[] { TimeZoneId, WindowsTimeZoneId })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // tenta o proximo id
            }
        }

        // Sem base de fusos (imagem minima): Brasilia nao tem horario de verao desde 2019.
        return TimeZoneInfo.CreateCustomTimeZone(TimeZoneId, TimeSpan.FromHours(-3), TimeZoneId, TimeZoneId);
    }
}
