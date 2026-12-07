using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

/// <summary>
/// Membros e convites de um agente (feature 023). Qualquer membro lista, convida e cancela
/// convites; so o dono remove membros. Agente de que o usuario nao e membro responde 404.
/// </summary>
[Authorize]
[ApiController]
[Route("agents/{id:long}")]
public class AgentMemberController : ControllerBase
{
    private readonly AgentMemberService _memberService;
    private readonly AgentInviteService _inviteService;
    private readonly IValidator<AgentInviteInsertInfo> _inviteValidator;

    public AgentMemberController(
        AgentMemberService memberService,
        AgentInviteService inviteService,
        IValidator<AgentInviteInsertInfo> inviteValidator)
    {
        _memberService = memberService;
        _inviteService = inviteService;
        _inviteValidator = inviteValidator;
    }

    [HttpGet("members")]
    public Task<IActionResult> ListMembers(long id) => RunAsync(async () =>
    {
        var (agent, members) = await _memberService.ListAsync(id, User.GetUserId());
        var result = members.Select(m => new AgentMemberInfo
        {
            UserId = m.UserId,
            Name = m.User?.Name ?? string.Empty,
            Email = m.User?.Email ?? string.Empty,
            IsOwner = m.UserId == agent.OwnerUserId,
            JoinedAt = m.CreatedAt
        })
        .OrderByDescending(m => m.IsOwner)
        .ToList();
        return Ok(Result<List<AgentMemberInfo>>.Success(result, "Membros listados com sucesso"));
    });

    // Declarada antes de members/{userId:long}; "me" nao casa com :long de qualquer forma.
    [HttpDelete("members/me")]
    public Task<IActionResult> Leave(long id) => RunAsync(async () =>
    {
        await _memberService.LeaveAsync(id, User.GetUserId());
        return Ok(Result<object>.Success(null!, "Você saiu do agente"));
    });

    [HttpDelete("members/{userId:long}")]
    public Task<IActionResult> RemoveMember(long id, long userId) => RunAsync(async () =>
    {
        await _memberService.RemoveAsync(id, userId, User.GetUserId());
        return Ok(Result<object>.Success(null!, "Membro removido"));
    });

    [HttpGet("invites")]
    public Task<IActionResult> ListInvites(long id) => RunAsync(async () =>
    {
        var invites = await _inviteService.ListPendingAsync(id, User.GetUserId());
        var result = invites.Select(i => ToInfo(i.Invite, i.Token)).ToList();
        return Ok(Result<List<AgentInviteInfo>>.Success(result, "Convites listados com sucesso"));
    });

    [HttpPost("invites")]
    public Task<IActionResult> CreateInvite(long id, [FromBody] AgentInviteInsertInfo info) => RunAsync(async () =>
    {
        var validation = await _inviteValidator.ValidateAsync(info);
        if (!validation.IsValid)
        {
            var errors = validation.Errors.Select(e => e.ErrorMessage).ToArray();
            return BadRequest(Result<object>.Failure(errors[0], errors));
        }

        var (invite, token, created, emailOutcome) = await _inviteService.CreateAsync(id, User.GetUserId(), info.Email);
        var result = ToInfo(invite, token);
        result.EmailStatus = emailOutcome.ToApiValue();
        var message = InviteMessage(created, emailOutcome, invite.Email);
        if (!created)
            return Ok(Result<AgentInviteInfo>.Success(result, message));

        return Created($"/agents/{id}/invites/{invite.AgentInviteId}",
            Result<AgentInviteInfo>.Success(result, message));
    });

    [HttpDelete("invites/{inviteId:long}")]
    public Task<IActionResult> CancelInvite(long id, long inviteId) => RunAsync(async () =>
    {
        await _inviteService.CancelAsync(id, inviteId, User.GetUserId());
        return Ok(Result<object>.Success(null!, "Convite cancelado"));
    });

    // Mensagens de contracts/api.md (feature 025): o convite vale mesmo quando o email falha.
    private static string InviteMessage(bool created, EmailSendOutcome outcome, string email)
    {
        if (outcome == EmailSendOutcome.Sent)
            return created
                ? $"Convite criado e enviado por email para {email}"
                : "Já havia um convite pendente: a validade foi renovada e o email foi reenviado";

        return created
            ? "Convite criado, mas o email não pôde ser enviado. Copie o link e envie para a pessoa"
            : "Validade renovada, mas o email não pôde ser enviado. Copie o link e envie para a pessoa";
    }

    private static AgentInviteInfo ToInfo(AgentInvite invite, string token) => new()
    {
        AgentInviteId = invite.AgentInviteId,
        Email = invite.Email,
        InvitedByName = invite.InvitedBy?.Name,
        ExpiresAt = invite.ExpiresAt,
        Token = token
    };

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
        catch (AgentOwnerRequiredException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, Result<object>.Failure(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(Result<object>.Failure(ex.Message));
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
