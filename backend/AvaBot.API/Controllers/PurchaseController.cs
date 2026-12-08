using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Historico de compras (feature 031, contracts/api.md): trocas de plano e tokens avulsos, por agente e
/// pela conta. Nada e cobrado nesta fase; sem exigencia de plano.
/// </summary>
[Authorize]
[ApiController]
public class PurchaseController : ControllerBase
{
    private readonly AgentPurchaseService _purchaseService;

    public PurchaseController(AgentPurchaseService purchaseService)
    {
        _purchaseService = purchaseService;
    }

    /// <summary>Compras do agente, mais recentes primeiro. Qualquer membro; quem nao e membro recebe 404.</summary>
    [HttpGet("agents/{id:long}/purchases")]
    public async Task<IActionResult> ListByAgent(long id, [FromQuery] int page = 1,
        [FromQuery] int pageSize = AgentPurchaseService.DefaultPageSize)
    {
        try
        {
            var result = await _purchaseService.ListByAgentAsync(id, User.GetUserId(), page, pageSize);
            return Ok(Result<AgentPurchaseListInfo>.Success(result, "Compras listadas com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "listar as compras");
        }
    }

    /// <summary>
    /// Compras de todos os agentes de que o usuario e membro hoje, mais recentes primeiro. agentId opcional
    /// filtra; um agente de fora devolve lista vazia.
    /// </summary>
    [HttpGet("me/purchases")]
    public async Task<IActionResult> ListMine([FromQuery] long? agentId, [FromQuery] int page = 1,
        [FromQuery] int pageSize = AgentPurchaseService.DefaultPageSize)
    {
        try
        {
            var result = await _purchaseService.ListForUserAsync(User.GetUserId(), agentId, page, pageSize);
            return Ok(Result<AgentPurchaseListInfo>.Success(result, "Compras listadas com sucesso"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return Failure(ex, "listar as compras");
        }
    }

    private IActionResult Failure(Exception ex, string action) => ex switch
    {
        KeyNotFoundException => NotFound(Result<object>.Failure("Agente nao encontrado")),
        UnauthorizedAccessException => Unauthorized(Result<object>.Failure("Credenciais invalidas")),
        InvalidOperationException or ArgumentException => BadRequest(Result<object>.Failure(ex.Message, new[] { ex.Message })),
        _ => StatusCode(500, Result<object>.Failure($"Erro ao {action}."))
    };
}
