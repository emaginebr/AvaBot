namespace AvaBot.DTO.Settings;

/// <summary>
/// Regras de cobranca do AvaBot (feature 032, research R3/R6/R9): preco dos pacotes de tokens, prazos do PIX e
/// do boleto e tratamento de atraso das assinaturas. Secao "Payments" do appsettings. Valores sempre decimal.
/// </summary>
public class PaymentsSettings
{
    public const string SectionName = "Payments";

    /// <summary>Custo de 1 milhao de tokens em US$ (US$ 6 por 20 milhoes).</summary>
    public decimal TokenCostUsdPerMillion { get; set; } = 0.30m;

    /// <summary>Multiplicador sobre o custo.</summary>
    public decimal TokenMarkup { get; set; } = 3m;

    /// <summary>Cotacao fixa do dolar em reais (Q1 = A).</summary>
    public decimal UsdBrlRate { get; set; } = 5.50m;

    /// <summary>Menor valor cobrado; pacotes abaixo ficam indisponiveis.</summary>
    public decimal MinimumChargeBrl { get; set; } = 5.00m;

    /// <summary>Validade do PIX avulso (o vencimento e a data de agora + estas horas).</summary>
    public int PixExpirationHours { get; set; } = 24;

    /// <summary>Vencimento do boleto: hoje + estes dias.</summary>
    public int BoletoDueDays { get; set; } = 3;

    /// <summary>Dias de atraso de uma renovacao ate o agente voltar ao Gratuito.</summary>
    public int OverdueGraceDays { get; set; } = 7;

    /// <summary>Dias de atraso para o segundo aviso.</summary>
    public int OverdueSecondNoticeDays { get; set; } = 3;

    /// <summary>Antecedencia do convite para assinar (agentes antigos em plano pago sem assinatura).</summary>
    public int SubscriptionInviteDays { get; set; } = 7;
}
