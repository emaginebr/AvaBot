using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.Extensions.Caching.Memory;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.API.Auth;

/// <summary>
/// Feature 036 (research R3): a policy padrao do [Authorize] exige o e-mail confirmado. A conta pendente so
/// acessa os endpoints com a policy PendingEmail (auth/me e a confirmacao do e-mail).
/// </summary>
public class EmailVerifiedRequirement : IAuthorizationRequirement
{
    /// <summary>Policy so com JWT e usuario autenticado, sem exigir o e-mail confirmado.</summary>
    public const string PendingEmailPolicy = "PendingEmail";

    /// <summary>Motivo da falha que o EmailVerificationAuthorizationResultHandler transforma no 403 com codigo.</summary>
    public const string FailureCode = "email_not_verified";
    public const string FailureMessage = "Confirme seu e-mail para continuar.";
}

/// <summary>
/// Consulta a conta do token. Guarda so o resultado positivo (60 s): o negativo nao fica em cache, para a
/// liberacao valer logo depois da confirmacao.
/// </summary>
public class EmailVerifiedHandler : AuthorizationHandler<EmailVerifiedRequirement>
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    private readonly IUserRepository<User> _users;
    private readonly IMemoryCache _cache;

    public EmailVerifiedHandler(IUserRepository<User> users, IMemoryCache cache)
    {
        _users = users;
        _cache = cache;
    }

    public static string CacheKey(long userId) => $"email-verified:{userId}";

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, EmailVerifiedRequirement requirement)
    {
        // Sem autenticacao quem responde e o RequireAuthenticatedUser (401); aqui nao ha o que conferir.
        if (context.User.Identity?.IsAuthenticated != true)
            return;

        long userId;
        try
        {
            userId = context.User.GetUserId();
        }
        catch (UnauthorizedAccessException)
        {
            context.Fail();
            return;
        }

        if (_cache.TryGetValue(CacheKey(userId), out bool verified) && verified)
        {
            context.Succeed(requirement);
            return;
        }

        var user = await _users.GetByIdAsync(userId);
        if (user == null)
        {
            context.Fail();
            return;
        }

        if (user.IsEmailVerified)
        {
            _cache.Set(CacheKey(userId), true, CacheDuration);
            context.Succeed(requirement);
            return;
        }

        context.Fail(new AuthorizationFailureReason(this, EmailVerifiedRequirement.FailureCode));
    }
}

/// <summary>
/// Transforma a recusa por e-mail nao confirmado em 403 com { sucesso, mensagem, codigo } no envelope atual.
/// Qualquer outro resultado segue o comportamento padrao (401 sem token, 403 sem permissao).
/// </summary>
public class EmailVerificationAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        var emailNotVerified = authorizeResult.Forbidden
            && authorizeResult.AuthorizationFailure?.FailureReasons
                .Any(r => r.Message == EmailVerifiedRequirement.FailureCode) == true;

        if (!emailNotVerified)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new
        {
            sucesso = false,
            mensagem = EmailVerifiedRequirement.FailureMessage,
            erros = Array.Empty<string>(),
            dados = (object?)null,
            codigo = EmailVerifiedRequirement.FailureCode
        });
    }
}
