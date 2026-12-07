using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services.AiUsage;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Consumo de tokens do dashboard (feature 026). Soma so os agentes de que o usuario logado e membro.
/// </summary>
[Authorize]
[ApiController]
public class UsageController : ControllerBase
{
    public const string InvalidPeriodMessage = "Período inválido. Use 7, 14 ou 30 dias.";

    private readonly AiUsageQueryService _queryService;

    public UsageController(AiUsageQueryService queryService)
    {
        _queryService = queryService;
    }

    [HttpGet("usage/summary")]
    public async Task<IActionResult> GetSummary([FromQuery] int? days)
    {
        try
        {
            if (days == null || !AiUsageQueryService.IsAllowedPeriod(days.Value))
                return BadRequest(Result<object>.Failure(InvalidPeriodMessage));

            var summary = await _queryService.GetSummaryAsync(User.GetUserId(), days.Value, DateTime.UtcNow);
            return Ok(Result<TokenUsageSummaryInfo>.Success(summary, "Consumo de tokens carregado"));
        }
        catch (Exception ex)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }
}
