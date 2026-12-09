using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using AvaBot.API.Auth;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Auth;

/// <summary>
/// Feature 036 (T026, research R3): a policy padrao exige o e-mail confirmado; so o resultado positivo vai
/// para o cache, para a liberacao valer logo depois da confirmacao.
/// </summary>
public class EmailVerifiedRequirementTest
{
    private const long UserId = 7;

    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly EmailVerifiedRequirement _requirement = new();
    private readonly EmailVerifiedHandler _sut;

    public EmailVerifiedRequirementTest()
    {
        _sut = new EmailVerifiedHandler(_users.Object, _cache);
    }

    private static User Account(bool verified) => new()
    {
        UserId = UserId,
        Name = "Ana",
        Email = "ana@exemplo.com",
        Status = 1,
        EmailVerifiedAt = verified ? DateTime.UtcNow.AddMinutes(-5) : null
    };

    private static ClaimsPrincipal Authenticated(string? userId = "7")
    {
        var claims = userId == null ? Array.Empty<Claim>() : new[] { new Claim(ClaimTypes.NameIdentifier, userId) };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private async Task<AuthorizationHandlerContext> HandleAsync(ClaimsPrincipal principal)
    {
        var context = new AuthorizationHandlerContext(new[] { _requirement }, principal, null);
        await _sut.HandleAsync(context);
        return context;
    }

    [Fact]
    public async Task Handle_ShouldFailWithTheEmailNotVerifiedReason_WhenTheAccountIsPending()
    {
        _users.Setup(r => r.GetByIdAsync(UserId)).ReturnsAsync(Account(verified: false));

        var context = await HandleAsync(Authenticated());

        Assert.True(context.HasFailed);
        Assert.False(context.HasSucceeded);
        Assert.Contains(context.FailureReasons, r => r.Message == EmailVerifiedRequirement.FailureCode);
    }

    [Fact]
    public async Task Handle_ShouldSucceed_WhenTheAccountIsVerified()
    {
        _users.Setup(r => r.GetByIdAsync(UserId)).ReturnsAsync(Account(verified: true));

        var context = await HandleAsync(Authenticated());

        Assert.True(context.HasSucceeded);
        Assert.False(context.HasFailed);
    }

    [Fact]
    public async Task Handle_ShouldCacheThePositiveResult()
    {
        _users.Setup(r => r.GetByIdAsync(UserId)).ReturnsAsync(Account(verified: true));

        await HandleAsync(Authenticated());
        var second = await HandleAsync(Authenticated());

        Assert.True(second.HasSucceeded);
        Assert.True(_cache.TryGetValue(EmailVerifiedHandler.CacheKey(UserId), out bool cached) && cached);
        _users.Verify(r => r.GetByIdAsync(UserId), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldNotCacheTheNegativeResult_SoTheConfirmationTakesEffectRightAway()
    {
        _users.SetupSequence(r => r.GetByIdAsync(UserId))
            .ReturnsAsync(Account(verified: false))
            .ReturnsAsync(Account(verified: true));

        var pending = await HandleAsync(Authenticated());
        Assert.False(_cache.TryGetValue(EmailVerifiedHandler.CacheKey(UserId), out _));

        var confirmed = await HandleAsync(Authenticated());

        Assert.True(pending.HasFailed);
        Assert.True(confirmed.HasSucceeded);
        _users.Verify(r => r.GetByIdAsync(UserId), Times.Exactly(2));
    }

    [Fact]
    public async Task Handle_ShouldDoNothing_WhenTheRequestIsNotAuthenticated()
    {
        var context = await HandleAsync(new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.False(context.HasFailed);
        Assert.False(context.HasSucceeded);
        _users.Verify(r => r.GetByIdAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenTheTokenHasNoUserId()
    {
        var context = await HandleAsync(Authenticated(userId: null));

        Assert.True(context.HasFailed);
        Assert.DoesNotContain(context.FailureReasons, r => r.Message == EmailVerifiedRequirement.FailureCode);
    }

    [Fact]
    public async Task Handle_ShouldFail_WhenTheUserDoesNotExist()
    {
        _users.Setup(r => r.GetByIdAsync(UserId)).ReturnsAsync((User?)null);

        var context = await HandleAsync(Authenticated());

        Assert.True(context.HasFailed);
    }

    [Fact]
    public async Task ResultHandler_ShouldWriteThe403WithTheEmailNotVerifiedCode()
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        var failure = AuthorizationFailure.Failed(new[]
        {
            new AuthorizationFailureReason(_sut, EmailVerifiedRequirement.FailureCode)
        });
        var nextCalled = false;

        await new EmailVerificationAuthorizationResultHandler().HandleAsync(
            _ => { nextCalled = true; return Task.CompletedTask; },
            http,
            new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build(),
            PolicyAuthorizationResult.Forbid(failure));

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, http.Response.StatusCode);
        http.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(http.Response.Body);
        Assert.False(json.RootElement.GetProperty("sucesso").GetBoolean());
        Assert.Equal(EmailVerifiedRequirement.FailureMessage, json.RootElement.GetProperty("mensagem").GetString());
        Assert.Equal("email_not_verified", json.RootElement.GetProperty("codigo").GetString());
    }
}
