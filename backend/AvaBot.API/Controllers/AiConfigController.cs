using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Tela "Modelos de IA" (feature 027, contracts/api.md) e saldo/lotes da pagina "Tokens de IA" (feature 033). Nenhuma
/// resposta traz chave de API.
/// </summary>
[Authorize]
[ApiController]
public class AiConfigController : ControllerBase
{
    private readonly AgentAiConfigService _service;
    private readonly IValidator<AgentAiConfigUpdateInfo> _validator;
    private readonly ITokenLotService _tokenLots;

    public AiConfigController(AgentAiConfigService service, IValidator<AgentAiConfigUpdateInfo> validator, ITokenLotService tokenLots)
    {
        _service = service;
        _validator = validator;
        _tokenLots = tokenLots;
    }

    [HttpGet("ai/catalog")]
    public IActionResult GetCatalog() =>
        Ok(Result<AiCatalogInfo>.Success(_service.GetCatalog(), "Catalogo obtido com sucesso"));

    [HttpGet("agents/{id:long}/ai-config")]
    public async Task<IActionResult> Get(long id)
    {
        try
        {
            var result = await _service.GetAsync(id, User.GetUserId());
            return Ok(Result<AgentAiConfigInfo>.Success(result, "Configuracao obtida com sucesso"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "obter a configuracao de IA");
        }
    }

    [HttpPut("agents/{id:long}/ai-config")]
    public async Task<IActionResult> Update(long id, [FromBody] AgentAiConfigUpdateInfo info)
    {
        try
        {
            await _validator.ValidateAndThrowAsync(info);
            var result = await _service.UpdateAsync(id, info, User.GetUserId());
            return Ok(Result<AgentAiConfigInfo>.Success(result, "Modelos de IA salvos com sucesso"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "salvar a configuracao de IA");
        }
    }

    [HttpPost("agents/{id:long}/ai-config/test")]
    public async Task<IActionResult> Test(long id, [FromBody] AgentAiConfigUpdateInfo info)
    {
        try
        {
            info.SystemPrompt = null;
            await _validator.ValidateAndThrowAsync(info);
            var result = await _service.TestAsync(id, info, User.GetUserId(), HttpContext.RequestAborted);
            return Ok(Result<AiConnectionTestResultInfo>.Success(result, "Teste de conexao executado"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "testar a conexao");
        }
    }

    [HttpGet("agents/{id:long}/token-quota")]
    public async Task<IActionResult> GetQuota(long id)
    {
        try
        {
            var result = await _service.GetQuotaAsync(id, User.GetUserId());
            return Ok(Result<TokenQuotaInfo>.Success(result, "Saldo obtido com sucesso"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "obter o saldo de tokens");
        }
    }

    /// <summary>
    /// Feature 033: lotes de tokens do agente para a tabela da pagina "Tokens de IA" (qualquer membro), do mais recente
    /// para o mais antigo, sem os lotes a liberar. pageSize de 1 a 50 (padrao 20).
    /// </summary>
    [HttpGet("agents/{id:long}/token-lots")]
    public async Task<IActionResult> GetTokenLots(long id, [FromQuery] int page = 1, [FromQuery] int pageSize = TokenLotService.DefaultPageSize)
    {
        try
        {
            var result = await _tokenLots.ListAsync(id, User.GetUserId(), page, pageSize);
            return Ok(Result<TokenLotPage>.Success(result, "Lotes obtidos com sucesso"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "obter os lotes de tokens");
        }
    }

    private IActionResult Failure(Exception ex, string action) => ex switch
    {
        ValidationException validation => BadRequest(Result<object>.Failure(
            string.Join("; ", validation.Errors.Select(e => e.ErrorMessage)),
            validation.Errors.Select(e => e.ErrorMessage).ToArray())),
        KeyNotFoundException => NotFound(Result<object>.Failure("Agente nao encontrado")),
        UnauthorizedAccessException => Unauthorized(Result<object>.Failure("Credenciais invalidas")),
        ArgumentException argument => BadRequest(Result<object>.Failure(argument.Message, new[] { argument.Message })),
        // A mensagem nao ecoa nada do provedor nem da chave.
        _ => StatusCode(500, Result<object>.Failure($"Erro ao {action}."))
    };
}
