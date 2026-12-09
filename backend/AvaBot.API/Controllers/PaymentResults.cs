using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.API.Controllers;

/// <summary>
/// Respostas de erro das rotas de pagamento (feature 032, T033): mensagens fixas. Nunca devolve a mensagem de uma
/// excecao do Asaas nem os valores enviados (ValidationException so com ErrorMessage, que sao fixas).
/// </summary>
internal static class PaymentResults
{
    public const string GenericErrorMessage = "Não foi possível concluir o pagamento agora. Tente de novo em instantes.";

    public static IActionResult Failure(ControllerBase controller, Exception ex, string notFoundMessage = "Agente nao encontrado") => ex switch
    {
        ValidationException validation => controller.BadRequest(Result<object>.Failure(
            validation.Errors.Select(e => e.ErrorMessage).FirstOrDefault() ?? SensitiveMessage,
            validation.Errors.Select(e => e.ErrorMessage).Distinct().ToArray())),
        PaymentRefusedException refused => controller.StatusCode(StatusCodes.Status402PaymentRequired, new Result<PaymentCheckoutInfo?>
        {
            Sucesso = false,
            // Mensagens fixas: a padrao ou, no cartao salvo (feature 034), "O cartao salvo foi recusado. Use outro cartao.".
            Mensagem = refused.Message,
            Erros = new[] { "payment_refused" },
            Dados = refused.Checkout
        }),
        // Feature 034: cartao salvo inexistente ou ligado a outro cliente do Asaas.
        SavedCardUnavailableException unavailable => controller.BadRequest(
            Result<object>.Failure(unavailable.Message, new[] { SavedCardUnavailableException.ErrorCode })),
        PaymentPendingConflictException pending => controller.Conflict(new Result<PaymentCheckoutInfo>
        {
            Sucesso = false,
            Mensagem = pending.Message,
            Erros = new[] { "payment_pending" },
            Dados = pending.Checkout
        }),
        SubscriptionPendingConflictException pendingSubscription => controller.Conflict(new Result<SubscriptionConflictInfo>
        {
            Sucesso = false,
            Mensagem = pendingSubscription.Message,
            Erros = new[] { SubscriptionPendingConflictException.ErrorCode },
            Dados = pendingSubscription.Info
        }),
        // Feature 028: a troca desliga recursos em uso; sem confirm, 409 com os recursos (antes do InvalidOperation).
        PlanChangeConfirmationRequiredException confirm => controller.Conflict(new Result<SubscriptionConflictInfo>
        {
            Sucesso = false,
            Mensagem = confirm.Message,
            Erros = new[] { PlanChangeConfirmationRequiredException.ErrorCode },
            Dados = new SubscriptionConflictInfo { LostFeatures = confirm.ToInfo().LostFeatures }
        }),
        PaymentUnavailableException or AsaasException => controller.StatusCode(StatusCodes.Status503ServiceUnavailable,
            Result<object>.Failure(PaymentUnavailableException.DefaultMessage, new[] { "payment_unavailable" })),
        AgentOwnerRequiredException owner => controller.StatusCode(StatusCodes.Status403Forbidden, Result<object>.Failure(owner.Message)),
        KeyNotFoundException => controller.NotFound(Result<object>.Failure(notFoundMessage)),
        UnauthorizedAccessException => controller.Unauthorized(Result<object>.Failure("Credenciais invalidas")),
        // As mensagens dos servicos de pagamento sao constantes (nenhuma traz dado enviado).
        ArgumentException or InvalidOperationException => controller.BadRequest(Result<object>.Failure(ex.Message, new[] { ex.Message })),
        _ => controller.StatusCode(StatusCodes.Status500InternalServerError, Result<object>.Failure(GenericErrorMessage))
    };

    private const string SensitiveMessage = "Dados inválidos.";

    /// <summary>IP do comprador (remoteIp do cartao), ja tratado pelos forwarded headers.</summary>
    public static string? RemoteIp(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip == null)
            return null;
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();
        return ip.ToString();
    }
}
