using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Filters;

/// <summary>
/// Recurso fora do plano do agente (feature 028, research R3): um ponto so converte a excecao em 403
/// com o envelope Result, o codigo plan_feature_unavailable e o plano minimo em dados
/// (contracts/api.md). Os controllers deixam a excecao passar ("when ex is not ...").
/// </summary>
public class PlanFeatureExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not PlanFeatureUnavailableException ex)
            return;

        context.Result = ToResult(ex);
        context.ExceptionHandled = true;
    }

    public static ObjectResult ToResult(PlanFeatureUnavailableException ex) =>
        new(new Result<PlanFeatureUnavailableInfo>
        {
            Sucesso = false,
            Mensagem = ex.Message,
            Erros = new[] { PlanFeatureUnavailableException.ErrorCode },
            Dados = ex.ToInfo()
        })
        {
            StatusCode = StatusCodes.Status403Forbidden
        };
}
