using AvaBot.DTO;

namespace AvaBot.Application.Services.Payments;

/// <summary>Pagamento desligado (sem Asaas:ApiKey) ou Asaas indisponivel: 503 com mensagem fixa (research R2).</summary>
public class PaymentUnavailableException : Exception
{
    public const string DefaultMessage = "Pagamento indisponível no momento.";

    public PaymentUnavailableException() : base(DefaultMessage) { }
}

/// <summary>
/// Cartao recusado pelo emissor: 402 com o checkout da compra recusada (nulo na troca do cartao da assinatura, que
/// nao tem compra).
/// </summary>
public class PaymentRefusedException : Exception
{
    public const string DefaultMessage = "Pagamento recusado pelo emissor do cartão.";

    public PaymentCheckoutInfo? Checkout { get; }

    public PaymentRefusedException(PaymentCheckoutInfo? checkout) : base(DefaultMessage)
    {
        Checkout = checkout;
    }
}

/// <summary>Ja existe uma compra pendente igual: 409 com o checkout dela.</summary>
public class PaymentPendingConflictException : Exception
{
    public const string DefaultMessage = "Já existe um pagamento pendente para este pacote.";

    public PaymentCheckoutInfo Checkout { get; }

    public PaymentPendingConflictException(PaymentCheckoutInfo checkout, string? message = null) : base(message ?? DefaultMessage)
    {
        Checkout = checkout;
    }
}

/// <summary>Ja existe uma assinatura pendente para o agente: 409 com o pendingPurchaseId (contracts/api.md).</summary>
public class SubscriptionPendingConflictException : Exception
{
    public const string DefaultMessage = "Já existe uma assinatura aguardando pagamento para este agente.";
    public const string ErrorCode = "subscription_pending";

    public SubscriptionConflictInfo Info { get; }

    public SubscriptionPendingConflictException(long? pendingPurchaseId) : base(DefaultMessage)
    {
        Info = new SubscriptionConflictInfo { PendingPurchaseId = pendingPurchaseId };
    }
}
