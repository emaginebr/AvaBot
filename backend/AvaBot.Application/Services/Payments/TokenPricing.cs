using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Email;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Preco dos pacotes de tokens (feature 032, research R3): tokens / 1.000.000 x TokenCostUsdPerMillion x
/// TokenMarkup x UsdBrlRate, arredondado a 2 casas (AwayFromZero), sempre em decimal. Com os valores padrao:
/// 2M = R$ 9,90, 5M = R$ 24,75 e 10M = R$ 49,50 (feature 035: o pacote de 1M, R$ 4,95, saiu por ficar abaixo do minimo).
/// </summary>
public class TokenPricing
{
    private const decimal OneMillion = 1_000_000m;

    private readonly PaymentsSettings _settings;

    public TokenPricing(IOptions<PaymentsSettings> settings)
    {
        _settings = settings.Value;
    }

    public decimal MinimumChargeBrl => _settings.MinimumChargeBrl;

    /// <summary>Preco em US$ (custo x margem).</summary>
    public decimal PriceUsd(long tokens) =>
        Math.Round(UnroundedUsd(tokens), 2, MidpointRounding.AwayFromZero);

    /// <summary>Preco em R$ pela cotacao fixa. E o valor cobrado e gravado na compra.</summary>
    public decimal PriceBrl(long tokens) =>
        Math.Round(UnroundedUsd(tokens) * _settings.UsdBrlRate, 2, MidpointRounding.AwayFromZero);

    /// <summary>O pacote atinge o valor minimo de cobranca.</summary>
    public bool IsAvailable(long tokens) => tokens > 0 && PriceBrl(tokens) >= _settings.MinimumChargeBrl;

    /// <summary>"Valor abaixo do mínimo de R$ 5,00 para pagamento."</summary>
    public string BelowMinimumMessage =>
        $"Valor abaixo do mínimo de {EmailFormatting.FormatMoney(_settings.MinimumChargeBrl)} para pagamento.";

    public List<TokenPackPriceInfo> List(IEnumerable<long> packs) => packs
        .Where(t => t > 0)
        .Distinct()
        .OrderBy(t => t)
        .Select(tokens =>
        {
            var available = IsAvailable(tokens);
            return new TokenPackPriceInfo
            {
                Tokens = tokens,
                PriceUsd = PriceUsd(tokens),
                PriceBrl = PriceBrl(tokens),
                Available = available,
                UnavailableReason = available ? null : BelowMinimumMessage
            };
        })
        .ToList();

    private decimal UnroundedUsd(long tokens) =>
        tokens / OneMillion * _settings.TokenCostUsdPerMillion * _settings.TokenMarkup;
}
