namespace AvaBot.DTO.Settings;

/// <summary>
/// Regras de cobranca do AvaBot (feature 032, research R3/R6/R9): preco dos pacotes de tokens, prazos do PIX e
/// do boleto e tratamento de atraso das assinaturas. Feature 033: periodo do plano e validade dos tokens comprados. Secao "Payments" do appsettings. Valores sempre decimal.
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

    /// <summary>Dias com a conta congelada (plano vencido sem pagamento) para o lembrete (feature 033, research R4).</summary>
    public int OverdueSecondNoticeDays { get; set; } = 3;

    /// <summary>Antecedencia do convite para assinar (agentes antigos em plano pago sem assinatura).</summary>
    public int SubscriptionInviteDays { get; set; } = 7;

    /// <summary>Feature 033 (research R2): dias de um periodo do plano, contados em dias de Brasilia.</summary>
    public int PlanPeriodDays { get; set; } = 30;

    /// <summary>Feature 033: periodos cobertos por um pagamento anual (12 x 30 = 360 dias).</summary>
    public int AnnualPeriods { get; set; } = 12;

    /// <summary>Feature 033 (FR-015): validade, em horas, do lote de um pacote de tokens comprado.</summary>
    public int PurchasedTokenValidityHours { get; set; } = 720;
}
