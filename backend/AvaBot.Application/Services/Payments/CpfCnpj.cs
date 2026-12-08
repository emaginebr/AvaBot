namespace AvaBot.Application.Services.Payments;

/// <summary>
/// CPF e CNPJ do pagador (feature 032, research R11): so digitos, validados pelo digito verificador e sempre
/// mascarados ao sair (resposta e log).
/// </summary>
public static class CpfCnpj
{
    public const string InvalidMessage = "Informe um CPF ou CNPJ válido.";

    /// <summary>So os digitos.</summary>
    public static string Normalize(string? value) =>
        new((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    public static bool IsValid(string? value)
    {
        var digits = Normalize(value);
        return digits.Length switch
        {
            11 => IsValidCpf(digits),
            14 => IsValidCnpj(digits),
            _ => false
        };
    }

    /// <summary>***.456.789-** (CPF), **.345.678/0001-** (CNPJ); nulo sem valor; "***" se nao reconhecido.</summary>
    public static string? Mask(string? value)
    {
        var d = Normalize(value);
        return d.Length switch
        {
            0 => null,
            11 => $"***.{d[3..6]}.{d[6..9]}-**",
            14 => $"**.{d[2..5]}.{d[5..8]}/{d[8..12]}-**",
            _ => "***"
        };
    }

    private static bool IsValidCpf(string d)
    {
        if (d.Distinct().Count() == 1)
            return false;

        var first = CheckDigit(d, 9, weightStart: 10);
        var second = CheckDigit(d, 10, weightStart: 11);
        return d[9] - '0' == first && d[10] - '0' == second;

        static int CheckDigit(string digits, int length, int weightStart)
        {
            var sum = 0;
            for (var i = 0; i < length; i++)
                sum += (digits[i] - '0') * (weightStart - i);
            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }
    }

    private static readonly int[] CnpjWeights1 = { 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
    private static readonly int[] CnpjWeights2 = { 6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };

    private static bool IsValidCnpj(string d)
    {
        if (d.Distinct().Count() == 1)
            return false;

        var first = CheckDigit(d, CnpjWeights1);
        var second = CheckDigit(d, CnpjWeights2);
        return d[12] - '0' == first && d[13] - '0' == second;

        static int CheckDigit(string digits, int[] weights)
        {
            var sum = 0;
            for (var i = 0; i < weights.Length; i++)
                sum += (digits[i] - '0') * weights[i];
            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }
    }
}
