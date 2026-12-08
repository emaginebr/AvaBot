using AutoMapper;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Tokens de acesso MCP do agente e registro de uso das funcoes (feature 029). Rotas do painel (JWT): qualquer
/// membro do agente. Plano sem MCP responde 403 pelo PlanFeatureExceptionFilter. O valor do token aparece so
/// na resposta da criacao e nunca e logado.
/// </summary>
[Authorize]
[ApiController]
[Route("agents/{id:long}")]
public class AgentMcpTokenController : ControllerBase
{
    public const string CreatedMessage = "Token criado. Copie o valor agora: ele não será exibido de novo.";

    private readonly AgentMcpTokenService _tokenService;
    private readonly IValidator<AgentMcpTokenInsertInfo> _insertValidator;
    private readonly EmailLinkBuilder _links;
    private readonly IMapper _mapper;

    public AgentMcpTokenController(
        AgentMcpTokenService tokenService,
        IValidator<AgentMcpTokenInsertInfo> insertValidator,
        EmailLinkBuilder links,
        IMapper mapper)
    {
        _tokenService = tokenService;
        _insertValidator = insertValidator;
        _links = links;
        _mapper = mapper;
    }

    /// <summary>Endereco do servidor MCP no ambiente atual (App:PublicUrl + /api/mcp).</summary>
    private string ServerUrl => $"{_links.BaseUrl}/api/mcp";

    [HttpGet("mcp-tokens")]
    public Task<IActionResult> List(long id) => RunAsync(async () =>
    {
        var (tokens, activeCount) = await _tokenService.ListAsync(id, User.GetUserId());
        var result = new AgentMcpTokenListInfo
        {
            Tokens = _mapper.Map<List<AgentMcpTokenInfo>>(tokens),
            ActiveCount = activeCount,
            MaxActive = AgentMcpTokenService.MaxActiveTokens
        };
        return Ok(Result<AgentMcpTokenListInfo>.Success(result, "Tokens listados com sucesso"));
    });

    [HttpPost("mcp-tokens")]
    public Task<IActionResult> Create(long id, [FromBody] AgentMcpTokenInsertInfo info) => RunAsync(async () =>
    {
        var validation = await _insertValidator.ValidateAsync(info);
        if (!validation.IsValid)
        {
            var errors = validation.Errors.Select(e => e.ErrorMessage).ToArray();
            return BadRequest(Result<object>.Failure(errors[0], errors));
        }

        var (token, plainToken) = await _tokenService.CreateAsync(id, User.GetUserId(), info.Name);
        var created = _mapper.Map<AgentMcpTokenCreatedInfo>(token);
        created.Token = plainToken;
        created.ServerUrl = ServerUrl;

        return Created($"/agents/{id}/mcp-tokens/{token.AgentMcpTokenId}",
            Result<AgentMcpTokenCreatedInfo>.Success(created, CreatedMessage));
    });

    [HttpDelete("mcp-tokens/{tokenId:long}")]
    public Task<IActionResult> Revoke(long id, long tokenId) => RunAsync(async () =>
    {
        var token = await _tokenService.RevokeAsync(id, User.GetUserId(), tokenId);
        return Ok(Result<AgentMcpTokenInfo>.Success(_mapper.Map<AgentMcpTokenInfo>(token), "Token revogado"));
    });

    [HttpGet("mcp-logs")]
    public Task<IActionResult> Logs(long id, [FromQuery] int page = 1, [FromQuery] int pageSize = AgentMcpTokenService.DefaultLogPageSize) => RunAsync(async () =>
    {
        var (items, total, currentPage, currentPageSize) = await _tokenService.GetLogsAsync(id, User.GetUserId(), page, pageSize);
        var result = new AgentFunctionLogPageInfo
        {
            Items = _mapper.Map<List<AgentFunctionLogInfo>>(items),
            Page = currentPage,
            PageSize = currentPageSize,
            Total = total
        };
        return Ok(Result<AgentFunctionLogPageInfo>.Success(result, "Registro de uso listado com sucesso"));
    });

    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Result<object>.Failure(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(Result<object>.Failure(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(Result<object>.Failure(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }
        catch (Exception ex) when (ex is not PlanFeatureUnavailableException)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }
}
