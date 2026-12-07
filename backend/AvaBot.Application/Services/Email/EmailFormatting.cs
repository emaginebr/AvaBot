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
