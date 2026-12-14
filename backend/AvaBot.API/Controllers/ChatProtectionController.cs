using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Chat;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Feature 040 (contracts/http-api.md): teto diario do canal publico e perguntas bloqueadas, na pagina "Tokens de IA".
/// Membros veem; so o dono altera o teto.
/// </summary>
[Authorize]
[ApiController]
public class ChatProtectionController : ControllerBase
{
    private readonly ChatProtectionService _service;
    private readonly IValidator<ChatProtectionUpdateInfo> _validator;

    public ChatProtectionController(ChatProtectionService service, IValidator<ChatProtectionUpdateInfo> validator)
    {
        _service = service;
        _validator = validator;
    }

    [HttpGet("agents/{id:long}/chat-protection")]
    public async Task<IActionResult> Get(long id)
    {
        try
        {
            var result = await _service.GetAsync(id, User.GetUserId());
            return Ok(Result<ChatProtectionInfo>.Success(result, "Proteção obtida com sucesso"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "obter a proteção do canal público");
        }
    }

    [HttpPut("agents/{id:long}/chat-protection")]
    public async Task<IActionResult> Update(long id, [FromBody] ChatProtectionUpdateInfo info)
    {
        try
        {
            await _validator.ValidateAndThrowAsync(info);
            var result = await _service.UpdateAsync(id, info, User.GetUserId());
            return Ok(Result<ChatProtectionInfo>.Success(result, "Teto diário salvo com sucesso"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "salvar o teto diário");
        }
    }

    [HttpGet("agents/{id:long}/chat-blocks")]
    public async Task<IActionResult> GetBlocks(long id, [FromQuery] int days = 30)
    {
        try
        {
            var result = await _service.GetBlocksAsync(id, User.GetUserId(), days);
            return Ok(Result<ChatBlocksSummaryInfo>.Success(result, "Bloqueios obtidos com sucesso"));
        }
        catch (Exception ex)
        {
            return Failure(ex, "obter as perguntas bloqueadas");
        }
    }

    private IActionResult Failure(Exception ex, string action) => ex switch
    {
        ValidationException validation => BadRequest(Result<object>.Failure(
            string.Join("; ", validation.Errors.Select(e => e.ErrorMessage)),
            validation.Errors.Select(e => e.ErrorMessage).ToArray())),
        KeyNotFoundException => NotFound(Result<object>.Failure("Agente nao encontrado")),
        AgentOwnerRequiredException owner => StatusCode(StatusCodes.Status403Forbidden, Result<object>.Failure(owner.Message)),
        ArgumentException argument => BadRequest(Result<object>.Failure(argument.Message, new[] { argument.Message })),
        _ => StatusCode(500, Result<object>.Failure($"Erro ao {action}."))
    };
}
