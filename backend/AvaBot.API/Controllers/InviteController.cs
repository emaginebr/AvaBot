using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Link de convite (feature 023). O resumo e publico; qualquer convite invalido responde o mesmo
/// 404, sem revelar agente nem email. O aceite exige a conta do email convidado.
/// </summary>
[Authorize]
[ApiController]
[Route("invites")]
public class InviteController : ControllerBase
{
    private readonly AgentInviteService _inviteService;
    private readonly IMapper _mapper;
    private readonly AgentAiConfigService _aiConfigService;
    private readonly AgentImageService _imageService;

    public InviteController(AgentInviteService inviteService, IMapper mapper, AgentAiConfigService aiConfigService, AgentImageService imageService)
    {
        _inviteService = inviteService;
        _mapper = mapper;
        _aiConfigService = aiConfigService;
        _imageService = imageService;
    }

    [AllowAnonymous]
    [HttpGet("{token}")]
    public async Task<IActionResult> Preview(string token)
    {
        try
        {
            var invite = await _inviteService.GetPreviewAsync(token);
            var preview = new InvitePreviewInfo
            {
                AgentName = invite.Agent?.Name ?? string.Empty,
                InvitedByName = invite.InvitedBy?.Name,
                Email = invite.Email,
                ExpiresAt = invite.ExpiresAt
            };
            return Ok(Result<InvitePreviewInfo>.Success(preview, "Convite válido"));
        }
        catch (KeyNotFoundException)
        {
            return NotFound(Result<object>.Failure(AgentInviteService.InvalidInviteMessage));
        }
        catch (Exception ex)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }

    [HttpPost("{token}/accept")]
    public async Task<IActionResult> Accept(string token)
    {
        try
        {
            var userId = User.GetUserId();
            var agent = await _inviteService.AcceptAsync(token, userId);
            var info = _mapper.Map<AgentInfo>(agent);
            info.IsOwner = agent.OwnerUserId == userId;
            _aiConfigService.ApplyEffective(info);
            await _imageService.ApplyAsync(info, agent);
            return Ok(Result<AgentInfo>.Success(info, "Convite aceito. O agente já está na sua lista"));
        }
        catch (KeyNotFoundException)
        {
            return NotFound(Result<object>.Failure(AgentInviteService.InvalidInviteMessage));
        }
        catch (AgentInviteEmailMismatchException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, Result<object>.Failure(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure("Credenciais invalidas"));
        }
        catch (Exception ex)
        {
            return StatusCode(500, Result<object>.Failure(ex.Message));
        }
    }
}
