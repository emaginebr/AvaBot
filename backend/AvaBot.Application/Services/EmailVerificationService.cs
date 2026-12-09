using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services;

/// <summary>
/// Confirmacao do e-mail por codigo de 6 digitos (feature 036, research R2 e R4). O codigo so existe em memoria
/// e no e-mail: no banco fica o hash, e nunca aparece em log nem em resposta.
/// </summary>
public interface IEmailVerificationService
{
    /// <summary>
    /// Gera e envia um codigo novo, invalidando os anteriores. Respeita 60 s entre envios e 5 por hora.
    /// Lanca EmailAlreadyVerifiedException, EmailVerificationRateLimitException ou EmailVerificationSendFailedException.
    /// </summary>
    Task<EmailVerificationSendInfo> SendAsync(User user);

    /// <summary>Envio pelo id da conta (reenvio). Mesmas regras de SendAsync.</summary>
    Task<EmailVerificationSendInfo> ResendAsync(long userId);

    /// <summary>
    /// Confere o codigo. Certo: confirma a conta e enfileira as boas-vindas uma unica vez. Conta ja confirmada:
    /// devolve o usuario sem mudar nada. Errado: soma uma tentativa (na 5a o codigo e invalidado) e lanca
    /// InvalidEmailVerificationCodeException.
    /// </summary>
    Task<User> ConfirmAsync(long userId, string code);

    /// <summary>
    /// Troca o e-mail de uma conta pendente e envia um codigo novo. Lanca EmailAlreadyVerifiedException,
    /// EmailInUseException ou EmailVerificationRateLimitException.
    /// </summary>
    Task<EmailVerificationChangeEmailResult> ChangeEmailAsync(long userId, string email);

    /// <summary>Situacao da confirmacao, para a tela ao recarregar.</summary>
    Task<EmailVerificationStatusInfo> GetStatusAsync(long userId);
}

public record EmailVerificationChangeEmailResult(User User, EmailVerificationSendInfo Send);

public class EmailVerificationService : IEmailVerificationService
{
    public const string InvalidCodeMessage = "Código inválido ou vencido.";
    public const string AlreadyVerifiedMessage = "Seu e-mail já está confirmado.";
    public const string EmailInUseMessage = "Este e-mail já tem conta.";
    public const string WaitToResendMessage = "Aguarde para reenviar o código.";
    public const string TooManySendsMessage = "Muitos envios. Tente de novo em alguns minutos.";
    public const string SendFailedMessage = "Não foi possível enviar o código. Tente de novo.";

    private readonly IUserRepository<User> _users;
    private readonly IEmailVerificationCodeRepository<EmailVerificationCode> _codes;
    private readonly IEmailNotificationService _emails;
    private readonly ILogger<EmailVerificationService> _logger;

    public EmailVerificationService(
        IUserRepository<User> users,
        IEmailVerificationCodeRepository<EmailVerificationCode> codes,
        IEmailNotificationService emails,
        ILogger<EmailVerificationService> logger)
    {
        _users = users;
        _codes = codes;
        _emails = emails;
        _logger = logger;
    }

    public async Task<EmailVerificationSendInfo> SendAsync(User user)
    {
        if (user.IsEmailVerified)
            throw new EmailAlreadyVerifiedException();

        var now = DateTime.UtcNow;
        await EnsureCanSendAsync(user.UserId, now);

        await _codes.InvalidateOpenAsync(user.UserId, now);

        var code = EmailVerificationCode.GenerateCode();
        // Enfileira antes de gravar: se a fila recusar, nada e gravado e o reenvio continua livre (R4).
        if (!_emails.EnqueueEmailVerification(user, code, EmailVerificationCode.ValidityMinutes))
        {
            _logger.LogWarning("Codigo de confirmacao nao enfileirado: userId={UserId}", user.UserId);
            throw new EmailVerificationSendFailedException();
        }

        var record = await _codes.CreateAsync(new EmailVerificationCode
        {
            UserId = user.UserId,
            Email = user.Email,
            CodeHash = EmailVerificationCode.ComputeHash(user.UserId, code),
            ExpiresAt = now.AddMinutes(EmailVerificationCode.ValidityMinutes),
            Attempts = 0,
            CreatedAt = now
        });

        _logger.LogInformation("Codigo de confirmacao enviado: userId={UserId} codeId={CodeId}",
            user.UserId, record.EmailVerificationCodeId);

        return new EmailVerificationSendInfo
        {
            ResendAvailableAt = AsUtc(now.AddSeconds(EmailVerificationCode.ResendCooldownSeconds)),
            ExpiresAt = AsUtc(record.ExpiresAt)
        };
    }

    public async Task<EmailVerificationSendInfo> ResendAsync(long userId)
    {
        var user = await GetUserAsync(userId);
        return await SendAsync(user);
    }

    public async Task<User> ConfirmAsync(long userId, string code)
    {
        var user = await GetUserAsync(userId);
        if (user.IsEmailVerified)
            return user;

        var now = DateTime.UtcNow;
        var current = await _codes.GetCurrentAsync(userId, now);
        if (current == null)
            throw new InvalidEmailVerificationCodeException(0, requiresNewCode: true);

        // Codigo enviado para outro e-mail (a conta trocou depois): nao vale mais.
        if (!string.Equals(current.Email, user.Email, StringComparison.Ordinal))
        {
            current.InvalidatedAt = now;
            await _codes.UpdateAsync(current);
            throw new InvalidEmailVerificationCodeException(0, requiresNewCode: true);
        }

        if (!EmailVerificationCode.HasExpectedFormat(code) || !current.Matches(code))
        {
            current.Attempts++;
            if (current.Attempts >= EmailVerificationCode.MaxAttempts)
                current.InvalidatedAt = now;
            await _codes.UpdateAsync(current);

            var attemptsLeft = current.InvalidatedAt != null ? 0 : current.AttemptsLeft;
            _logger.LogWarning("Codigo de confirmacao errado: userId={UserId} codeId={CodeId} tentativas={Attempts}",
                userId, current.EmailVerificationCodeId, current.Attempts);
            throw new InvalidEmailVerificationCodeException(attemptsLeft, requiresNewCode: attemptsLeft == 0);
        }

        current.UsedAt = now;
        await _codes.UpdateAsync(current);

        // So a transicao de pendente para confirmado envia as boas-vindas (R4), mesmo com confirmacoes simultaneas.
        var transitioned = await _users.MarkEmailVerifiedAsync(userId, now);
        user.EmailVerifiedAt ??= now;
        user.UpdatedAt = now;

        _logger.LogInformation("E-mail confirmado: userId={UserId} codeId={CodeId}", userId, current.EmailVerificationCodeId);
        if (transitioned)
            _emails.EnqueueWelcome(user);

        return user;
    }

    public async Task<EmailVerificationChangeEmailResult> ChangeEmailAsync(long userId, string email)
    {
        var user = await GetUserAsync(userId);
        if (user.IsEmailVerified)
            throw new EmailAlreadyVerifiedException();

        var normalized = User.NormalizeEmail(email);
        if (!string.Equals(normalized, user.Email, StringComparison.Ordinal))
        {
            if (await _users.EmailExistsAsync(normalized))
                throw new EmailInUseException();

            // Confere os limites antes de trocar: um 429 nao deixa o e-mail trocado sem codigo.
            await EnsureCanSendAsync(userId, DateTime.UtcNow);

            user.Email = normalized;
            user = await _users.UpdateAsync(user);
            _logger.LogInformation("E-mail trocado antes da confirmacao: userId={UserId}", userId);
        }

        var send = await SendAsync(user);
        return new EmailVerificationChangeEmailResult(user, send);
    }

    public async Task<EmailVerificationStatusInfo> GetStatusAsync(long userId)
    {
        var user = await GetUserAsync(userId);
        var status = new EmailVerificationStatusInfo
        {
            Email = user.Email,
            EmailVerified = user.IsEmailVerified
        };
        if (user.IsEmailVerified)
            return status;

        var now = DateTime.UtcNow;
        var (blockedUntil, _) = await GetSendBlockAsync(userId, now);
        var current = await _codes.GetCurrentAsync(userId, now);
        status.ResendAvailableAt = blockedUntil.HasValue ? AsUtc(blockedUntil.Value) : null;
        status.ExpiresAt = current != null && current.Email == user.Email ? AsUtc(current.ExpiresAt) : null;
        return status;
    }

    private async Task<User> GetUserAsync(long userId)
    {
        return await _users.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("Usuario nao encontrado");
    }

    private async Task EnsureCanSendAsync(long userId, DateTime now)
    {
        var (blockedUntil, message) = await GetSendBlockAsync(userId, now);
        if (blockedUntil.HasValue)
        {
            _logger.LogInformation("Envio do codigo de confirmacao bloqueado pelo limite: userId={UserId}", userId);
            throw new EmailVerificationRateLimitException(message!, AsUtc(blockedUntil.Value));
        }
    }

    /// <summary>Quando o proximo envio fica livre (nulo = livre agora) e a mensagem do limite atingido.</summary>
    private async Task<(DateTime? BlockedUntil, string? Message)> GetSendBlockAsync(long userId, DateTime now)
    {
        var last = await _codes.GetLastAsync(userId);
        DateTime? cooldownUntil = last?.CreatedAt.AddSeconds(EmailVerificationCode.ResendCooldownSeconds);

        var hourAgo = now.AddHours(-1);
        var sentLastHour = await _codes.CountSinceAsync(userId, hourAgo);
        if (sentLastHour >= EmailVerificationCode.MaxSendsPerHour)
        {
            var first = await _codes.GetFirstCreatedSinceAsync(userId, hourAgo) ?? now;
            var until = first.AddHours(1);
            if (cooldownUntil.HasValue && cooldownUntil.Value > until)
                until = cooldownUntil.Value;
            return (until, TooManySendsMessage);
        }

        if (cooldownUntil.HasValue && cooldownUntil.Value > now)
            return (cooldownUntil, WaitToResendMessage);

        return (null, null);
    }

    // As colunas sao timestamp sem fuso gravadas em UTC: a resposta sai com "Z" para a contagem do frontend.
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
