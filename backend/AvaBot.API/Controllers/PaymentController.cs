using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.API.Filters;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Pagamentos (feature 032, contracts/api.md): situacao e cancelamento de uma compra, dados do pagador e assinatura do
/// plano do agente (agents/{id}/subscription). Erros com mensagens fixas; as rotas que recebem cartao usam
/// [SensitivePayload] (400 sem eco dos valores).
/// </summary>
[Authorize]
[ApiController]
public class PaymentController : ControllerBase
{
    private readonly PaymentQueryService _queryService;
    private readonly PaymentCustomerService _customerService;
    private readonly IValidator<BillingProfileUpdateInfo> _billingValidator;
    private readonly SubscriptionService _subscriptionService;
    private readonly SubscriptionCheckoutService _subscriptionCheckout;
    private readonly IValidator<SubscriptionCheckoutInfo> _subscriptionValidator;
    private readonly IValidator<SubscriptionCardUpdateInfo> _cardValidator;
    private readonly SavedCardService _savedCards;
    private readonly BoletoDownloadService _boletoDownload;

    public PaymentController(
        PaymentQueryService queryService,
        PaymentCustomerService customerService,
        IValidator<BillingProfileUpdateInfo> billingValidator,
        SubscriptionService subscriptionService,
        SubscriptionCheckoutService subscriptionCheckout,
        IValidator<SubscriptionCheckoutInfo> subscriptionValidator,
        IValidator<SubscriptionCardUpdateInfo> cardValidator,
        SavedCardService savedCards,
        BoletoDownloadService boletoDownload)
    {
        _queryService = queryService;
        _customerService = customerService;
        _billingValidator = billingValidator;
        _subscriptionService = subscriptionService;
        _subscriptionCheckout = subscriptionCheckout;
        _subscriptionValidator = subscriptionValidator;
        _cardValidator = cardValidator;
        _savedCards = savedCards;
        _boletoDownload = boletoDownload;
    }

    /// <summary>Pagamento da compra (PIX e boleto lidos do Asaas na hora). Membros do agente; os demais recebem 404.</summary>
    [HttpGet("purchases/{purchaseId:long}/payment")]
    public async Task<IActionResult> GetPayment(long purchaseId, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _queryService.GetAsync(purchaseId, User.GetUserId(), cancellationToken);
            return Ok(Result<PaymentCheckoutInfo>.Success(result, "Pagamento obtido com sucesso"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex, PaymentQueryService.PurchaseNotFoundMessage);
        }
    }

    /// <summary>
    /// PDF do boleto da compra (feature 038, contracts/api.md secao 1), baixado pela API: a resposta nao traz endereco do
    /// provedor. Membros do agente; os demais recebem 404. 400 quando a compra nao e boleto; 503 boleto_unavailable
    /// quando o PDF nao pode ser obtido agora.
    /// </summary>
    [HttpGet("purchases/{purchaseId:long}/boleto")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DownloadBoleto(long purchaseId, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _boletoDownload.DownloadAsync(purchaseId, User.GetUserId(), cancellationToken);
            switch (result.Status)
            {
                case BoletoDownloadStatus.Ok:
                    Response.Headers.CacheControl = "no-store";
                    Response.Headers.XContentTypeOptions = "nosniff";
                    return File(result.Content!, "application/pdf", result.FileName);
                case BoletoDownloadStatus.NotFound:
                    return NotFound(Result<object>.Failure(PaymentQueryService.PurchaseNotFoundMessage));
                case BoletoDownloadStatus.NoBoleto:
                    return BadRequest(Result<object>.Failure(BoletoDownloadService.NoBoletoMessage,
                        new[] { BoletoDownloadService.NoBoletoMessage }));
                default:
                    return StatusCode(StatusCodes.Status503ServiceUnavailable, Result<object>.Failure(
                        BoletoDownloadService.UnavailableMessage, new[] { BoletoDownloadService.UnavailableErrorCode }));
            }
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex, PaymentQueryService.PurchaseNotFoundMessage);
        }
    }

    /// <summary>Cancela uma compra pendente e apaga a cobranca no Asaas. So o dono.</summary>
    [HttpPost("purchases/{purchaseId:long}/cancel")]
    public async Task<IActionResult> Cancel(long purchaseId, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _queryService.CancelAsync(purchaseId, User.GetUserId(), cancellationToken);
            return Ok(Result<PaymentCheckoutInfo>.Success(result, "Pagamento cancelado"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex, PaymentQueryService.PurchaseNotFoundMessage);
        }
    }

    /// <summary>CPF/CNPJ do pagador, mascarado.</summary>
    [HttpGet("me/billing-profile")]
    public async Task<IActionResult> GetBillingProfile()
    {
        try
        {
            var result = await _customerService.GetProfileAsync(User.GetUserId());
            return Ok(Result<BillingProfileInfo>.Success(result, "Dados do pagador obtidos com sucesso"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    /// <summary>Grava o CPF/CNPJ do pagador (validado pelo digito verificador). Devolve mascarado.</summary>
    [SensitivePayload]
    [HttpPut("me/billing-profile")]
    public async Task<IActionResult> UpdateBillingProfile([FromBody] BillingProfileUpdateInfo info)
    {
        try
        {
            await _billingValidator.ValidateAndThrowAsync(info);
            var result = await _customerService.UpdateProfileAsync(User.GetUserId(), info.CpfCnpj);
            return Ok(Result<BillingProfileInfo>.Success(result, "Dados do pagador atualizados"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    /// <summary>
    /// Cartao salvo do usuario logado (feature 034): bandeira, final e data; dados nulo sem cartao. O token nunca
    /// aparece.
    /// </summary>
    [HttpGet("me/saved-card")]
    public async Task<IActionResult> GetSavedCard()
    {
        try
        {
            var result = await _savedCards.GetInfoAsync(User.GetUserId());
            return Ok(Result<SavedCardInfo?>.Success(result, result == null ? "Nenhum cartão salvo" : "Cartão salvo obtido com sucesso"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    /// <summary>
    /// Remove o cartao salvo do usuario logado (feature 034). 200 "Cartão removido." mesmo sem cartao. As assinaturas
    /// ativas continuam cobrando no cartao delas.
    /// </summary>
    [HttpDelete("me/saved-card")]
    public async Task<IActionResult> DeleteSavedCard()
    {
        try
        {
            await _savedCards.DeleteAsync(User.GetUserId());
            return Ok(Result<object?>.Success(null, SavedCardService.RemovedMessage));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    /// <summary>
    /// Assinatura do plano do agente: a atual (ativa, em atraso ou cancelada ainda no periodo pago) ou a pendente, com
    /// o pendingPurchaseId a pagar, overdueSince e graceEndsAt. Membros do agente; status "none" sem assinatura.
    /// </summary>
    [HttpGet("agents/{id:long}/subscription")]
    public async Task<IActionResult> GetSubscription(long id)
    {
        try
        {
            var result = await _subscriptionService.GetInfoAsync(id, User.GetUserId());
            return Ok(Result<AgentSubscriptionInfo>.Success(result, "Assinatura obtida com sucesso"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    /// <summary>
    /// Assina um plano pago (primeira assinatura, upgrade ou troca de mensal para anual) e responde 201 com o
    /// PaymentCheckoutInfo da primeira cobranca. O plano muda so na confirmacao (no cartao aprovado, ja na resposta).
    /// So o dono. 400 plano gratuito/invalido; 402 cartao recusado; 409 assinatura pendente (pendingPurchaseId) ou
    /// recursos em uso sem confirm (lostFeatures); 503 pagamento desligado.
    /// </summary>
    [SensitivePayload]
    [HttpPost("agents/{id:long}/subscription")]
    public async Task<IActionResult> StartSubscription(long id, [FromBody] SubscriptionCheckoutInfo info, CancellationToken cancellationToken)
    {
        try
        {
            await _subscriptionValidator.ValidateAndThrowAsync(info, cancellationToken);
            var result = await _subscriptionCheckout.StartAsync(id, User.GetUserId(), info.PlanKey, info.BillingCycle, info.Confirm,
                info.Payment, PaymentResults.RemoteIp(HttpContext), cancellationToken);
            return StatusCode(StatusCodes.Status201Created, Result<PaymentCheckoutInfo>.Success(result,
                result.Status == PurchasePaymentStatus.Paid.ToKey() ? "Assinatura confirmada" : "Assinatura criada"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    /// <summary>
    /// Cancela a assinatura e apaga as cobrancas pendentes no Asaas; o plano continua ate endsAt. Sem assinatura
    /// ativa, cancela a pendente. So o dono. Responde 200 com a assinatura.
    /// </summary>
    [HttpDelete("agents/{id:long}/subscription")]
    public async Task<IActionResult> CancelSubscription(long id)
    {
        try
        {
            var result = await _subscriptionService.CancelForOwnerAsync(id, User.GetUserId());
            return Ok(Result<AgentSubscriptionInfo>.Success(result, "Assinatura cancelada"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    /// <summary>
    /// Troca o cartao das proximas cobrancas. So o dono. Responde 200 com card { brand, last4 } (feature 034: e
    /// cardSaved/cardSavedMessage com saveCard). Aceita o cartao salvo (useSavedCard). 400 sem assinatura no cartao ou
    /// saved_card_unavailable; 402 cartao recusado; 503 pagamento desligado.
    /// </summary>
    [SensitivePayload]
    [HttpPut("agents/{id:long}/subscription/card")]
    public async Task<IActionResult> UpdateSubscriptionCard(long id, [FromBody] SubscriptionCardUpdateInfo info, CancellationToken cancellationToken)
    {
        try
        {
            await _cardValidator.ValidateAndThrowAsync(info, cancellationToken);
            var card = await _subscriptionService.UpdateCardAsync(id, User.GetUserId(), info,
                PaymentResults.RemoteIp(HttpContext), cancellationToken);
            return Ok(Result<SubscriptionCardResultInfo>.Success(new SubscriptionCardResultInfo { Card = card }, "Cartão da assinatura atualizado"));
        }
        catch (Exception ex)
        {
            return PaymentResults.Failure(this, ex);
        }
    }
}
