using AvaBot.DTO;
using AvaBot.DTO.Asaas;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Regras e conversao do cartao (feature 032, research R4). Usado pelos validadores e pelo checkout. Nada aqui
/// guarda, loga ou devolve dados do cartao.
/// </summary>
public static class PaymentCardRules
{
    public static string Digits(string? value) => new((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    /// <summary>13 a 19 digitos e digito de Luhn valido (espacos e tracos ignorados).</summary>
    public static bool IsValidNumber(string? number)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Any(c => !char.IsAsciiDigit(c) && c != ' ' && c != '-'))
            return false;
        var digits = Digits(number);
        if (digits.Length is < 13 or > 19)
            return false;

        var sum = 0;
        var doubleIt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var n = digits[i] - '0';
            if (doubleIt)
            {
                n *= 2;
                if (n > 9) n -= 9;
            }
            sum += n;
            doubleIt = !doubleIt;
        }
        return sum % 10 == 0;
    }

    /// <summary>Mes de 1 a 12, com 1 ou 2 digitos.</summary>
    public static int? ParseMonth(string? month) =>
        int.TryParse(month?.Trim(), out var m) && month!.Trim().Length <= 2 && m is >= 1 and <= 12 ? m : null;

    /// <summary>Ano com 4 digitos, ou 2 (somado a 2000).</summary>
    public static int? ParseYear(string? year)
    {
        var y = year?.Trim() ?? string.Empty;
        if (!y.All(char.IsAsciiDigit) || !int.TryParse(y, out var value))
            return null;
        return y.Length switch
        {
            2 => 2000 + value,
            4 => value,
            _ => null
        };
    }

    /// <summary>O cartao vale ate o ultimo dia do mes de validade.</summary>
    public static bool IsNotExpired(string? month, string? year, DateTime utcNow)
    {
        var m = ParseMonth(month);
        var y = ParseYear(year);
        if (m == null || y == null)
            return false;
        return y.Value > utcNow.Year || (y.Value == utcNow.Year && m.Value >= utcNow.Month);
    }

    public static bool IsValidCcv(string? ccv) =>
        !string.IsNullOrEmpty(ccv) && ccv.All(char.IsAsciiDigit) && ccv.Length is 3 or 4;

    public static bool IsValidPostalCode(string? postalCode) => Digits(postalCode).Length == 8
        && (postalCode ?? string.Empty).All(c => char.IsAsciiDigit(c) || c == '-' || c == '.' || c == ' ');

    /// <summary>Telefone com DDD: 10 ou 11 digitos.</summary>
    public static bool IsValidPhone(string? phone) => Digits(phone).Length is 10 or 11;

    public static AsaasCreditCardInfo ToAsaas(CreditCardInfo card) => new()
    {
        HolderName = (card.HolderName ?? string.Empty).Trim(),
        Number = Digits(card.Number),
        ExpiryMonth = (ParseMonth(card.ExpiryMonth) ?? 0).ToString("00"),
        ExpiryYear = (ParseYear(card.ExpiryYear) ?? 0).ToString("0000"),
        Ccv = (card.Ccv ?? string.Empty).Trim()
    };

    public static AsaasCreditCardHolderInfo ToAsaas(CreditCardHolderInfo holder)
    {
        var phone = Digits(holder.Phone);
        return new AsaasCreditCardHolderInfo
        {
            Name = (holder.Name ?? string.Empty).Trim(),
            Email = (holder.Email ?? string.Empty).Trim(),
            CpfCnpj = CpfCnpj.Normalize(holder.CpfCnpj),
            PostalCode = Digits(holder.PostalCode),
            AddressNumber = (holder.AddressNumber ?? string.Empty).Trim(),
            Phone = phone.Length == 10 ? phone : null,
            MobilePhone = phone.Length == 11 ? phone : null
        };
    }
}
