using AutoMapper;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.API.Controllers;

[ApiController]
[Route("auth")]
public class AuthController : ControllerBase
{
    private const string InvalidCredentialsMessage = "Credenciais invalidas";
    public const string ForgotPasswordMessage = "Se houver uma conta com este email, enviamos as instruções para redefinir a senha.";
    public const string ResetPasswordMessage = "Senha redefinida. Entre com a senha nova.";

    private readonly UserService _userService;
    private readonly JwtTokenIssuer _tokenIssuer;
    private readonly IMapper _mapper;
    private readonly IValidator<UserRegisterInfo> _registerValidator;
    private readonly IValidator<UserLoginInfo> _loginValidator;
    private readonly IValidator<UserUpdateInfo> _updateValidator;
    private readonly IValidator<UserPasswordChangeInfo> _passwordValidator;
    private readonly IValidator<ForgotPasswordInfo> _forgotValidator;
    private readonly IValidator<ResetPasswordInfo> _resetValidator;
    private readonly IEmailVerificationService _emailVerification;
    private readonly IValidator<EmailVerificationConfirmInfo> _confirmValidator;
    private readonly IValidator<EmailVerificationChangeEmailInfo> _changeEmailValidator;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        UserService userService,
        JwtTokenIssuer tokenIssuer,
        IMapper mapper,
        IValidator<UserRegisterInfo> registerValidator,
        IValidator<UserLoginInfo> loginValidator,
        IValidator<UserUpdateInfo> updateValidator,
        IValidator<UserPasswordChangeInfo> passwordValidator,
        IValidator<ForgotPasswordInfo> forgotValidator,
        IValidator<ResetPasswordInfo> resetValidator,
        IEmailVerificationService emailVerification,
        IValidator<EmailVerificationConfirmInfo> confirmValidator,
        IValidator<EmailVerificationChangeEmailInfo> changeEmailValidator,
        ILogger<AuthController> logger)
    {
        _userService = userService;
        _tokenIssuer = tokenIssuer;
        _mapper = mapper;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _updateValidator = updateValidator;
        _passwordValidator = passwordValidator;
        _forgotValidator = forgotValidator;
        _resetValidator = resetValidator;
        _emailVerification = emailVerification;
        _confirmValidator = confirmValidator;
        _changeEmailValidator = changeEmailValidator;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] UserRegisterInfo info)
    {
        var validation = await _registerValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<AuthResultInfo>(validation));

        try
        {
            var user = await _userService.RegisterAsync(info);
            var result = BuildAuthResult(user);
            return Created("/auth/me", Result<AuthResultInfo>.Success(result, "Conta criada com sucesso"));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(Result<AuthResultInfo>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao criar conta");
            return StatusCode(500, Result<AuthResultInfo>.Failure("Erro ao criar conta"));
        }
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] UserLoginInfo info)
    {
        var validation = await _loginValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<AuthResultInfo>(validation));

        try
        {
            var user = await _userService.AuthenticateAsync(info.Email, info.Password);
            if (user == null)
                return Unauthorized(Result<AuthResultInfo>.Failure(InvalidCredentialsMessage));

            var result = BuildAuthResult(user);
            return Ok(Result<AuthResultInfo>.Success(result, "Login realizado com sucesso"));
        }
        catch (InvalidOperationException ex)
        {
            // Bloqueio por excesso de tentativas (FR-007): mesma familia de mensagem generica.
            return Unauthorized(Result<AuthResultInfo>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao autenticar");
            return StatusCode(500, Result<AuthResultInfo>.Failure("Erro ao autenticar"));
        }
    }

    // Feature 036: a conta pendente tambem consulta e edita o nome (policy PendingEmail).
    [Authorize(Policy = EmailVerifiedRequirement.PendingEmailPolicy)]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        try
        {
            var user = await _userService.GetAsync(User.GetUserId());
            if (user == null)
                return NotFound(Result<UserInfo>.Failure("Usuario nao encontrado"));

            return Ok(Result<UserInfo>.Success(_mapper.Map<UserInfo>(user)));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<UserInfo>.Failure(InvalidCredentialsMessage));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao consultar conta");
            return StatusCode(500, Result<UserInfo>.Failure("Erro ao consultar conta"));
        }
    }

    [Authorize(Policy = EmailVerifiedRequirement.PendingEmailPolicy)]
    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe([FromBody] UserUpdateInfo info)
    {
        var validation = await _updateValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<UserInfo>(validation));

        try
        {
            var user = await _userService.UpdateNameAsync(User.GetUserId(), info.Name);
            return Ok(Result<UserInfo>.Success(_mapper.Map<UserInfo>(user), "Conta atualizada com sucesso"));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<UserInfo>.Failure(InvalidCredentialsMessage));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Result<UserInfo>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao atualizar conta");
            return StatusCode(500, Result<UserInfo>.Failure("Erro ao atualizar conta"));
        }
    }

    [Authorize]
    [HttpPut("me/password")]
    public async Task<IActionResult> ChangePassword([FromBody] UserPasswordChangeInfo info)
    {
        var validation = await _passwordValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<object>(validation));

        try
        {
            await _userService.ChangePasswordAsync(User.GetUserId(), info.CurrentPassword, info.NewPassword);
            return Ok(Result<object>.Success(null!, "Senha alterada com sucesso"));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<object>.Failure(InvalidCredentialsMessage));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(Result<object>.Failure(ex.Message));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Result<object>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao alterar senha");
            return StatusCode(500, Result<object>.Failure("Erro ao alterar senha"));
        }
    }

    /// <summary>
    /// Pede o link de recuperacao (feature 025). Responde sempre a mesma mensagem, exista ou nao a
    /// conta (FR-002); o email sai em segundo plano.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("password/forgot")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordInfo info)
    {
        var validation = await _forgotValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<object>(validation));

        try
        {
            await _userService.RequestPasswordResetAsync(info.Email);
            return Ok(Result<object>.Success(null!, ForgotPasswordMessage));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao solicitar a recuperação de senha");
            return StatusCode(500, Result<object>.Failure("Erro ao solicitar a recuperação de senha"));
        }
    }

    /// <summary>Define a senha nova com o token do link (feature 025). Nao emite token de login.</summary>
    [AllowAnonymous]
    [HttpPost("password/reset")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordInfo info)
    {
        var validation = await _resetValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<object>(validation));

        try
        {
            await _userService.ResetPasswordAsync(info.Token, info.NewPassword);
            return Ok(Result<object>.Success(null!, ResetPasswordMessage));
        }
        catch (InvalidPasswordResetTokenException ex)
        {
            return BadRequest(Result<object>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao redefinir a senha");
            return StatusCode(500, Result<object>.Failure("Erro ao redefinir a senha"));
        }
    }

    // ---------- Feature 036: confirmacao do e-mail (policy PendingEmail) ----------

    /// <summary>Situacao da confirmacao, usada pela tela ao recarregar.</summary>
    [Authorize(Policy = EmailVerifiedRequirement.PendingEmailPolicy)]
    [HttpGet("email-verification")]
    public async Task<IActionResult> GetEmailVerification()
    {
        try
        {
            var status = await _emailVerification.GetStatusAsync(User.GetUserId());
            return Ok(Result<EmailVerificationStatusInfo>.Success(status));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<EmailVerificationStatusInfo>.Failure(InvalidCredentialsMessage));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Result<EmailVerificationStatusInfo>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao consultar a confirmacao do e-mail");
            return StatusCode(500, Result<EmailVerificationStatusInfo>.Failure("Erro ao consultar a confirmação do e-mail"));
        }
    }

    /// <summary>Confere o codigo de 6 digitos. Conta ja confirmada tambem responde 200.</summary>
    [Authorize(Policy = EmailVerifiedRequirement.PendingEmailPolicy)]
    [HttpPost("email-verification/confirm")]
    public async Task<IActionResult> ConfirmEmail([FromBody] EmailVerificationConfirmInfo info)
    {
        var validation = await _confirmValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<UserInfo>(validation));

        try
        {
            var user = await _emailVerification.ConfirmAsync(User.GetUserId(), info.Code);
            return Ok(Result<UserInfo>.Success(_mapper.Map<UserInfo>(user), "E-mail confirmado"));
        }
        catch (InvalidEmailVerificationCodeException ex)
        {
            return BadRequest(new Result<EmailVerificationFailureInfo>
            {
                Sucesso = false,
                Mensagem = ex.Message,
                Dados = new EmailVerificationFailureInfo { AttemptsLeft = ex.AttemptsLeft, RequiresNewCode = ex.RequiresNewCode }
            });
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<UserInfo>.Failure(InvalidCredentialsMessage));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Result<UserInfo>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao confirmar o e-mail");
            return StatusCode(500, Result<UserInfo>.Failure("Erro ao confirmar o e-mail"));
        }
    }

    /// <summary>Envia um codigo novo (60 s entre envios e no maximo 5 por hora).</summary>
    [Authorize(Policy = EmailVerifiedRequirement.PendingEmailPolicy)]
    [HttpPost("email-verification/resend")]
    public async Task<IActionResult> ResendEmailVerification()
    {
        try
        {
            var sent = await _emailVerification.ResendAsync(User.GetUserId());
            return Ok(Result<EmailVerificationSendInfo>.Success(sent, "Código enviado"));
        }
        catch (EmailAlreadyVerifiedException ex)
        {
            return Conflict(Result<EmailVerificationSendInfo>.Failure(ex.Message));
        }
        catch (EmailVerificationRateLimitException ex)
        {
            return RateLimited(ex);
        }
        catch (EmailVerificationSendFailedException ex)
        {
            return StatusCode(503, Result<EmailVerificationSendInfo>.Failure(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<EmailVerificationSendInfo>.Failure(InvalidCredentialsMessage));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Result<EmailVerificationSendInfo>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao reenviar o codigo de confirmacao");
            return StatusCode(500, Result<EmailVerificationSendInfo>.Failure("Erro ao reenviar o código"));
        }
    }

    /// <summary>Troca o e-mail de uma conta pendente e envia um codigo para o e-mail novo.</summary>
    [Authorize(Policy = EmailVerifiedRequirement.PendingEmailPolicy)]
    [HttpPut("email-verification/email")]
    public async Task<IActionResult> ChangePendingEmail([FromBody] EmailVerificationChangeEmailInfo info)
    {
        var validation = await _changeEmailValidator.ValidateAsync(info);
        if (!validation.IsValid)
            return BadRequest(ValidationFailure<EmailVerificationChangeEmailResultInfo>(validation));

        try
        {
            var result = await _emailVerification.ChangeEmailAsync(User.GetUserId(), info.Email);
            var data = new EmailVerificationChangeEmailResultInfo
            {
                User = _mapper.Map<UserInfo>(result.User),
                ResendAvailableAt = result.Send.ResendAvailableAt,
                ExpiresAt = result.Send.ExpiresAt
            };
            return Ok(Result<EmailVerificationChangeEmailResultInfo>.Success(data, "E-mail trocado. Enviamos um código novo."));
        }
        catch (EmailInUseException ex)
        {
            return Conflict(Result<EmailVerificationChangeEmailResultInfo>.Failure(ex.Message));
        }
        catch (EmailAlreadyVerifiedException ex)
        {
            return Conflict(Result<EmailVerificationChangeEmailResultInfo>.Failure(ex.Message));
        }
        catch (EmailVerificationRateLimitException ex)
        {
            return RateLimited(ex);
        }
        catch (EmailVerificationSendFailedException ex)
        {
            return StatusCode(503, Result<EmailVerificationChangeEmailResultInfo>.Failure(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(Result<EmailVerificationChangeEmailResultInfo>.Failure(InvalidCredentialsMessage));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(Result<EmailVerificationChangeEmailResultInfo>.Failure(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao trocar o e-mail pendente");
            return StatusCode(500, Result<EmailVerificationChangeEmailResultInfo>.Failure("Erro ao trocar o e-mail"));
        }
    }

    private ObjectResult RateLimited(EmailVerificationRateLimitException ex)
    {
        return StatusCode(StatusCodes.Status429TooManyRequests, new Result<EmailVerificationSendInfo>
        {
            Sucesso = false,
            Mensagem = ex.Message,
            Dados = new EmailVerificationSendInfo { ResendAvailableAt = ex.ResendAvailableAt }
        });
    }

    private AuthResultInfo BuildAuthResult(User user)
    {
        var (token, expiresAt) = _tokenIssuer.Issue(user);
        return new AuthResultInfo
        {
            Token = token,
            ExpiresAt = expiresAt,
            User = _mapper.Map<UserInfo>(user)
        };
    }

    private static Result<T> ValidationFailure<T>(FluentValidation.Results.ValidationResult validation)
    {
        var errors = validation.Errors.Select(e => e.ErrorMessage).ToArray();
        return Result<T>.Failure(errors.FirstOrDefault() ?? "Dados invalidos", errors);
    }
}
