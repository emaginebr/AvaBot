using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Planos dos agentes (feature 028, contracts/api.md): catalogo, plano do agente, previa e troca, e
/// pacotes de tokens avulsos. Nao ha cobranca: escolher ou trocar vale na hora.
/// </summary>
[Authorize]
[ApiController]
public class PlanController : ControllerBase
{
    private readonly AgentPlanService _planService;
    private readonly TokenPackService _tokenPackService;
    private readonly IValidator<AgentPlanChangeInfo> _changeValidator;
    private readonly IValidator<TokenPackInsertInfo> _packValidator;

    public PlanController(
        AgentPlanService planService,
        TokenPackService tokenPackService,
        IValidator<AgentPlanChangeInfo> changeValidator,
        IValidator<TokenPackInsertInfo> packValidator)
    {
        _planService = planService;
        _tokenPackService = tokenPackService;
        _changeValidator = changeValidator;
        _packValidator = packValidator;
    }

    /// <summary>Catalogo de planos ativos, na ordem de exibicao, e os pacotes de tokens avulsos.</summary>
    [AllowAnonymous]
    [HttpGet("plans")]
    public IActionResult GetCatalog() =>
        Ok(Result<PlanCatalogInfo>.Success(_planService.GetCatalog(), "Planos listados com sucesso"));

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

    /// <summary>Adiciona um pacote de tokens avulsos (credito imediato). So o dono. Devolve o saldo.</summary>
    [HttpPost("agents/{id:long}/token-packs")]
    public async Task<IActionResult> AddTokenPack(long id, [FromBody] TokenPackInsertInfo info)
    {
        try
        {
            await _packValidator.ValidateAndThrowAsync(info);
            var result = await _tokenPackService.AddAsync(id, User.GetUserId(), info.Tokens);
            return Ok(Result<TokenQuotaInfo>.Success(result, "Pacote de tokens adicionado"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "adicionar o pacote de tokens");
        }
    }

    private IActionResult Failure(Exception ex, string action) => ex switch
    {
        ValidationException validation => BadRequest(Result<object>.Failure(
            validation.Errors.Select(e => e.ErrorMessage).FirstOrDefault() ?? validation.Message,
            validation.Errors.Select(e => e.ErrorMessage).Distinct().ToArray())),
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
