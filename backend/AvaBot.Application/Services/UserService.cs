using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Email;
using AvaBot.DTO;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services;

public class UserService
{
    public const string EmailInUseMessage = "Este e-mail ja esta em uso";
    public const string LockedMessage = "Credenciais invalidas. Muitas tentativas; aguarde 15 minutos";
    public const string WrongCurrentPasswordMessage = "Senha atual incorreta";
    public const string InvalidResetLinkMessage = "Link inválido ou expirado. Peça um novo.";

    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockWindow = TimeSpan.FromMinutes(15);

    private readonly IUserRepository<User> _repository;
    private readonly IPasswordHasher _hasher;
    private readonly IMemoryCache _cache;
    private readonly IPasswordResetRepository<PasswordReset> _resets;
    private readonly IEmailNotificationService _emails;
    private readonly IEmailVerificationService _emailVerification;
    private readonly ILogger<UserService> _logger;

    public UserService(
        IUserRepository<User> repository,
        IPasswordHasher hasher,
        IMemoryCache cache,
        IPasswordResetRepository<PasswordReset> resets,
        IEmailNotificationService emails,
        IEmailVerificationService emailVerification,
        ILogger<UserService> logger)
    {
        _repository = repository;
        _hasher = hasher;
        _cache = cache;
        _resets = resets;
        _emails = emails;
        _emailVerification = emailVerification;
        _logger = logger;
    }

    public async Task<User> RegisterAsync(UserRegisterInfo info)
    {
        var email = User.NormalizeEmail(info.Email);

        if (await _repository.EmailExistsAsync(email))
            throw new InvalidOperationException(EmailInUseMessage);

        var user = new User
        {
            Name = info.Name.Trim(),
            Email = email,
            PasswordHash = _hasher.Hash(info.Password),
            Status = 1
        };

        var created = await _repository.CreateAsync(user);
        _logger.LogInformation("Conta criada: userId={UserId} email={Email}", created.UserId, created.Email);
        // Feature 036 (research R4): o cadastro envia o codigo de confirmacao; as boas-vindas saem so na
        // confirmacao. Uma falha no envio nao desfaz a conta: a tela de confirmacao permite reenviar.
        try
        {
            await _emailVerification.SendAsync(created);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Codigo de confirmacao nao enviado no cadastro: userId={UserId} ({Error})",
                created.UserId, ex.GetType().Name);
        }
        return created;
    }

    /// <summary>
    /// Devolve o usuario em sucesso e null em qualquer falha (e-mail inexistente, senha errada,
    /// conta inativa): o chamador responde sempre a mesma mensagem generica (FR-006).
    /// Lanca InvalidOperationException quando o e-mail esta bloqueado por excesso de falhas (FR-007).
    /// </summary>
    public async Task<User?> AuthenticateAsync(string email, string password)
    {
        var normalized = User.NormalizeEmail(email);

        if (_cache.TryGetValue(LockKey(normalized), out _))
            throw new InvalidOperationException(LockedMessage);

        var user = await _repository.GetByEmailAsync(normalized);
        var ok = user != null && user.IsActive && _hasher.Verify(password, user.PasswordHash);

        if (!ok)
        {
            RegisterFailure(normalized);
            return null;
        }

        _cache.Remove(FailKey(normalized));
        _cache.Remove(LockKey(normalized));
        return user;
    }

    public async Task<User?> GetAsync(long userId)
    {
        return await _repository.GetByIdAsync(userId);
    }

    public async Task<User> UpdateNameAsync(long userId, string name)
    {
        var user = await _repository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("Usuario nao encontrado");

        user.Name = name.Trim();
        return await _repository.UpdateAsync(user);
    }

    public async Task ChangePasswordAsync(long userId, string currentPassword, string newPassword)
    {
        var user = await _repository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("Usuario nao encontrado");

        if (!_hasher.Verify(currentPassword, user.PasswordHash))
            throw new InvalidOperationException(WrongCurrentPasswordMessage);

        user.PasswordHash = _hasher.Hash(newPassword);
        await _repository.UpdateAsync(user);
        _logger.LogInformation("Senha alterada: userId={UserId}", userId);
        _emails.EnqueuePasswordChanged(user, DateTime.UtcNow);
    }

    /// <summary>
    /// Pedido de recuperacao de senha (feature 025, FR-002 e FR-005). Nao devolve nada e nao lanca
    /// por conta inexistente, inativa ou acima do limite: o chamador responde sempre a mesma
    /// mensagem. O email sai pela fila, entao o tempo de resposta nao revela se a conta existe.
    /// </summary>
    public async Task RequestPasswordResetAsync(string email)
    {
        var normalized = User.NormalizeEmail(email);
        var user = await _repository.GetByEmailAsync(normalized);
        if (user == null || !user.IsActive)
            return;

        var now = DateTime.UtcNow;
        var recent = await _resets.CountCreatedSinceAsync(user.UserId, now.AddHours(-1));
        if (recent >= PasswordReset.MaxRequestsPerHour)
        {
            _logger.LogWarning("Recuperação de senha acima do limite: userId={UserId}", user.UserId);
            return;
        }

        await _resets.CancelPendingAsync(user.UserId, now);
        var token = PasswordReset.GenerateToken();
        var reset = await _resets.AddAsync(new PasswordReset
        {
            UserId = user.UserId,
            TokenHash = PasswordReset.ComputeHash(token),
            Status = PasswordResetStatus.Pending,
            ExpiresAt = now.AddHours(PasswordReset.ValidityHours)
        });
        _logger.LogInformation("Recuperação de senha pedida: userId={UserId} passwordResetId={ResetId}",
            user.UserId, reset.PasswordResetId);

        _emails.EnqueuePasswordReset(user, token, PasswordReset.ValidityHours * 60);
    }

    /// <summary>
    /// Define a senha nova com o token do link (FR-004). Qualquer link invalido (formato, inexistente,
    /// usado, cancelado, vencido ou de conta inativa) lanca InvalidPasswordResetTokenException.
    /// </summary>
    public async Task ResetPasswordAsync(string token, string newPassword)
    {
        if (!PasswordReset.HasExpectedFormat(token))
            throw new InvalidPasswordResetTokenException();

        var now = DateTime.UtcNow;
        var reset = await _resets.GetByTokenHashAsync(PasswordReset.ComputeHash(token));
        var user = reset?.User;
        if (reset == null || user == null || !reset.IsUsableAt(now) || !user.IsActive)
            throw new InvalidPasswordResetTokenException();

        user.PasswordHash = _hasher.Hash(newPassword);
        await _repository.UpdateAsync(user);

        reset.Status = PasswordResetStatus.Used;
        reset.UsedAt = now;
        await _resets.UpdateAsync(reset);

        // A pessoa provou ter o email: libera o bloqueio por tentativas de login.
        var email = User.NormalizeEmail(user.Email);
        _cache.Remove(FailKey(email));
        _cache.Remove(LockKey(email));

        _logger.LogInformation("Senha redefinida pelo link: userId={UserId} passwordResetId={ResetId}",
            user.UserId, reset.PasswordResetId);
        _emails.EnqueuePasswordChanged(user, now);
    }

    private void RegisterFailure(string normalizedEmail)
    {
        var key = FailKey(normalizedEmail);
        var failures = _cache.TryGetValue(key, out int current) ? current + 1 : 1;

        if (failures >= MaxFailedAttempts)
        {
            _cache.Set(LockKey(normalizedEmail), true, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = LockWindow });
            _cache.Remove(key);
            _logger.LogWarning("Login bloqueado por {Minutes} min apos {Count} falhas: email={Email}", LockWindow.TotalMinutes, failures, normalizedEmail);
            return;
        }

        _cache.Set(key, failures, new MemoryCacheEntryOptions { SlidingExpiration = LockWindow });
    }

    private static string FailKey(string email) => $"login-fail:{email}";
    private static string LockKey(string email) => $"login-lock:{email}";
}
