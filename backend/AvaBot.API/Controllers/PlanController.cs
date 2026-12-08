using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.API.Filters;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.API.Controllers;

/// <summary>
/// Planos dos agentes (feature 028, contracts/api.md): catalogo, plano do agente, previa e troca, e
/// pacotes de tokens avulsos. Feature 032: o pacote de tokens e pago pelo Asaas (PIX, boleto ou cartao) e so e
/// creditado na confirmacao; o catalogo traz o preco dos pacotes e a disponibilidade do pagamento.
/// </summary>
[Authorize]
[ApiController]
public class PlanController : ControllerBase
{
    private readonly AgentPlanService _planService;
    private readonly TokenPackService _tokenPackService;
    private readonly TokenCheckoutService _checkoutService;
    private readonly IValidator<AgentPlanChangeInfo> _changeValidator;
    private readonly IValidator<TokenPackPurchaseInfo> _packValidator;

    public PlanController(
        AgentPlanService planService,
        TokenPackService tokenPackService,
        TokenCheckoutService checkoutService,
        IValidator<AgentPlanChangeInfo> changeValidator,
        IValidator<TokenPackPurchaseInfo> packValidator)
    {
        _planService = planService;
        _tokenPackService = tokenPackService;
        _checkoutService = checkoutService;
        _changeValidator = changeValidator;
        _packValidator = packValidator;
    }

    /// <summary>
    /// Catalogo de planos ativos, na ordem de exibicao, os pacotes de tokens avulsos com o preco (tokenPackPrices) e
    /// a disponibilidade do pagamento (payments).
    /// </summary>
    [AllowAnonymous]
    [HttpGet("plans")]
    public IActionResult GetCatalog() =>
        Ok(Result<PlanCatalogInfo>.Success(_checkoutService.DecorateCatalog(_planService.GetCatalog()), "Planos listados com sucesso"));

    /// <summary>Plano atual do agente, ciclo, datas e historico. Qualquer membro.</summary>
    [HttpGet("agents/{id:long}/plan")]
    public async Task<IActionResult> GetAgentPlan(long id)
    {
        try
        {
            var result = await _planService.GetAsync(id, User.GetUserId());
            return Ok(Result<AgentPlanInfo>.Success(result, "Plano obtido com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "obter o plano");
        }
    }

    /// <summary>O que a troca faria, sem trocar. So o dono.</summary>
    [HttpGet("agents/{id:long}/plan/preview")]
    public async Task<IActionResult> Preview(long id, [FromQuery] string? planKey, [FromQuery] string? billingCycle)
    {
        try
        {
            var result = await _planService.PreviewAsync(id, User.GetUserId(), planKey, billingCycle);
            return Ok(Result<PlanPreviewInfo>.Success(result, "Previa obtida com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "calcular a troca de plano");
        }
    }

    /// <summary>Troca o plano e/ou o ciclo. So o dono; com recursos em uso desligados, exige confirm.</summary>
    [HttpPut("agents/{id:long}/plan")]
    public async Task<IActionResult> Change(long id, [FromBody] AgentPlanChangeInfo info)
    {
        try
        {
            await _changeValidator.ValidateAndThrowAsync(info);
            var result = await _planService.ChangeAsync(id, User.GetUserId(), info);
            return Ok(Result<AgentPlanInfo>.Success(result, "Plano atualizado com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "trocar o plano");
        }
    }

    /// <summary>Pacotes de tokens avulsos do agente, mais recentes primeiro (ate 50). Qualquer membro.</summary>
    [HttpGet("agents/{id:long}/token-packs")]
    public async Task<IActionResult> ListTokenPacks(long id)
    {
        try
        {
            var result = await _tokenPackService.ListAsync(id, User.GetUserId());
            return Ok(Result<TokenPackListInfo>.Success(result, "Pacotes listados com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "listar os pacotes de tokens");
        }
    }

    /// <summary>
    /// Compra um pacote de tokens avulsos (feature 032): cria a compra e a cobranca e responde 201 com o
    /// PaymentCheckoutInfo. O credito entra so na confirmacao (no cartao aprovado, ja na resposta). So o dono.
    /// 402 cartao recusado; 409 compra pendente igual (com o checkout dela); 503 pagamento desligado.
    /// </summary>
    [SensitivePayload]
    [HttpPost("agents/{id:long}/token-packs")]
    public async Task<IActionResult> BuyTokenPack(long id, [FromBody] TokenPackPurchaseInfo info, CancellationToken cancellationToken)
    {
        try
        {
            await _packValidator.ValidateAndThrowAsync(info, cancellationToken);
            var result = await _checkoutService.StartAsync(id, User.GetUserId(), info.Tokens, info.Payment,
                PaymentResults.RemoteIp(HttpContext), cancellationToken);
            return StatusCode(StatusCodes.Status201Created, Result<PaymentCheckoutInfo>.Success(result,
                result.Status == PurchasePaymentStatus.Paid.ToKey() ? "Pagamento confirmado" : "Pagamento criado"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return PaymentResults.Failure(this, ex);
        }
    }

    private IActionResult Failure(Exception ex, string action) => ex switch
    {
        ValidationException validation => BadRequest(Result<object>.Failure(
            validation.Errors.Select(e => e.ErrorMessage).FirstOrDefault() ?? validation.Message,
            validation.Errors.Select(e => e.ErrorMessage).Distinct().ToArray())),
        // Feature 032 (T042): upgrade, troca para anual ou plano pago sem assinatura so com pagamento.
        PaymentRequiredException payment => StatusCode(StatusCodes.Status402PaymentRequired, new Result<RequiresPaymentInfo>
        {
            Sucesso = false,
            Mensagem = payment.Message,
            Erros = new[] { PaymentRequiredException.ErrorCode },
            Dados = payment.Info
        }),
        PaymentUnavailableException or AsaasException => StatusCode(StatusCodes.Status503ServiceUnavailable,
            Result<object>.Failure(PaymentUnavailableException.DefaultMessage, new[] { "payment_unavailable" })),
        PlanChangeConfirmationRequiredException confirm => Conflict(new Result<PlanChangeConfirmationInfo>
        {
            Sucesso = false,
            Mensagem = confirm.Message,
            Erros = new[] { PlanChangeConfirmationRequiredException.ErrorCode },
            Dados = confirm.ToInfo()
        }),
        AgentOwnerRequiredException owner => StatusCode(StatusCodes.Status403Forbidden, Result<object>.Failure(owner.Message)),
        KeyNotFoundException => NotFound(Result<object>.Failure("Agente nao encontrado")),
        UnauthorizedAccessException => Unauthorized(Result<object>.Failure("Credenciais invalidas")),
        InvalidOperationException or ArgumentException => BadRequest(Result<object>.Failure(ex.Message, new[] { ex.Message })),
        _ => StatusCode(500, Result<object>.Failure($"Erro ao {action}."))
    };
}
