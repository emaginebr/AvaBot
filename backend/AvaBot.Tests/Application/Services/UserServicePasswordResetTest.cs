using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services;

/// <summary>Feature 025: recuperacao de senha e emails disparados pelo UserService.</summary>
public class UserServicePasswordResetTest
{
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IPasswordResetRepository<PasswordReset>> _resets = new();
    private readonly Mock<IEmailNotificationService> _emails = new();
    private readonly Mock<IEmailVerificationService> _verification = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly UserService _sut;

    public UserServicePasswordResetTest()
    {
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns((string p) => $"hash:{p}");
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string p, string stored) => stored == $"hash:{p}");
        _users.Setup(r => r.UpdateAsync(It.IsAny<User>())).ReturnsAsync((User u) => u);
        _resets.Setup(r => r.AddAsync(It.IsAny<PasswordReset>())).ReturnsAsync((PasswordReset r) => { r.PasswordResetId = 1; return r; });
        _resets.Setup(r => r.UpdateAsync(It.IsAny<PasswordReset>())).ReturnsAsync((PasswordReset r) => r);

        _sut = new UserService(_users.Object, _hasher.Object, _cache, _resets.Object, _emails.Object, _verification.Object, NullLogger<UserService>.Instance);
    }

    private static User Ana(int status = 1) => new()
    {
        UserId = 7,
        Name = "Ana",
        Email = "ana@exemplo.com",
        PasswordHash = "hash:senha-antiga-123",
        Status = status
    };

    private (PasswordReset Reset, string Token) StoredReset(User user, PasswordResetStatus status = PasswordResetStatus.Pending,
        int expiresInMinutes = 30)
    {
        var token = PasswordReset.GenerateToken();
        var reset = new PasswordReset
        {
            PasswordResetId = 3,
            UserId = user.UserId,
            User = user,
            TokenHash = PasswordReset.ComputeHash(token),
            Status = status,
            ExpiresAt = DateTime.UtcNow.AddMinutes(expiresInMinutes)
        };
        _resets.Setup(r => r.GetByTokenHashAsync(reset.TokenHash)).ReturnsAsync(reset);
        return (reset, token);
    }

    // ---------- Pedido ----------

    [Fact]
    public async Task RequestPasswordReset_ShouldStoreOnlyTheHash_CancelPrevious_AndEnqueueEmail()
    {
        var user = Ana();
        _users.Setup(r => r.GetByEmailAsync("ana@exemplo.com")).ReturnsAsync(user);
        PasswordReset? stored = null;
        _resets.Setup(r => r.AddAsync(It.IsAny<PasswordReset>())).Callback<PasswordReset>(r => stored = r).ReturnsAsync((PasswordReset r) => r);
        string? sentToken = null;
        _emails.Setup(e => e.EnqueuePasswordReset(user, It.IsAny<string>(), 60)).Callback<User, string, int>((_, t, _) => sentToken = t);

        await _sut.RequestPasswordResetAsync("  Ana@Exemplo.com ");

        Assert.NotNull(stored);
        Assert.NotNull(sentToken);
        Assert.True(PasswordReset.HasExpectedFormat(sentToken));
        Assert.Equal(PasswordReset.ComputeHash(sentToken!), stored!.TokenHash);
        Assert.DoesNotContain(sentToken!, stored.TokenHash);
        Assert.Equal(PasswordResetStatus.Pending, stored.Status);
        Assert.InRange(stored.ExpiresAt, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));
        _resets.Verify(r => r.CancelPendingAsync(7, It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task RequestPasswordReset_ShouldDoNothing_WhenAccountDoesNotExist()
    {
        _users.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync((User?)null);

        await _sut.RequestPasswordResetAsync("ninguem@exemplo.com");

        _resets.Verify(r => r.AddAsync(It.IsAny<PasswordReset>()), Times.Never);
        _emails.Verify(e => e.EnqueuePasswordReset(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task RequestPasswordReset_ShouldDoNothing_WhenAccountIsInactive()
    {
        _users.Setup(r => r.GetByEmailAsync("ana@exemplo.com")).ReturnsAsync(Ana(status: 0));

        await _sut.RequestPasswordResetAsync("ana@exemplo.com");

        _resets.Verify(r => r.AddAsync(It.IsAny<PasswordReset>()), Times.Never);
        _emails.Verify(e => e.EnqueuePasswordReset(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task RequestPasswordReset_ShouldStopAtThreePerHour()
    {
        _users.Setup(r => r.GetByEmailAsync("ana@exemplo.com")).ReturnsAsync(Ana());
        _resets.Setup(r => r.CountCreatedSinceAsync(7, It.IsAny<DateTime>())).ReturnsAsync(PasswordReset.MaxRequestsPerHour);

        await _sut.RequestPasswordResetAsync("ana@exemplo.com");

        _resets.Verify(r => r.CancelPendingAsync(It.IsAny<long>(), It.IsAny<DateTime>()), Times.Never);
        _resets.Verify(r => r.AddAsync(It.IsAny<PasswordReset>()), Times.Never);
        _emails.Verify(e => e.EnqueuePasswordReset(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task RequestPasswordReset_ShouldCountTheLastHourOnly()
    {
        _users.Setup(r => r.GetByEmailAsync("ana@exemplo.com")).ReturnsAsync(Ana());
        DateTime? since = null;
        _resets.Setup(r => r.CountCreatedSinceAsync(7, It.IsAny<DateTime>())).Callback<long, DateTime>((_, s) => since = s).ReturnsAsync(2);

        await _sut.RequestPasswordResetAsync("ana@exemplo.com");

        Assert.NotNull(since);
        Assert.InRange(since!.Value, DateTime.UtcNow.AddMinutes(-61), DateTime.UtcNow.AddMinutes(-59));
        _resets.Verify(r => r.AddAsync(It.IsAny<PasswordReset>()), Times.Once);
    }

    // ---------- Redefinicao ----------

    [Fact]
    public async Task ResetPassword_ShouldChangePassword_MarkUsed_UnlockLogin_AndEnqueueNotice()
    {
        var user = Ana();
        var (reset, token) = StoredReset(user);
        _cache.Set("login-fail:ana@exemplo.com", 3);
        _cache.Set("login-lock:ana@exemplo.com", true);

        await _sut.ResetPasswordAsync(token, "senha-nova-123");

        Assert.Equal("hash:senha-nova-123", user.PasswordHash);
        Assert.Equal(PasswordResetStatus.Used, reset.Status);
        Assert.NotNull(reset.UsedAt);
        Assert.False(_cache.TryGetValue("login-fail:ana@exemplo.com", out _));
        Assert.False(_cache.TryGetValue("login-lock:ana@exemplo.com", out _));
        _emails.Verify(e => e.EnqueuePasswordChanged(user, It.IsAny<DateTime>()), Times.Once);
    }

    [Theory]
    [InlineData(PasswordResetStatus.Used, 30)]
    [InlineData(PasswordResetStatus.Cancelled, 30)]
    [InlineData(PasswordResetStatus.Pending, -1)]
    public async Task ResetPassword_ShouldRefuse_UsedCancelledOrExpiredLinks(PasswordResetStatus status, int expiresInMinutes)
    {
        var user = Ana();
        var (_, token) = StoredReset(user, status, expiresInMinutes);

        var ex = await Assert.ThrowsAsync<InvalidPasswordResetTokenException>(() => _sut.ResetPasswordAsync(token, "senha-nova-123"));

        Assert.Equal(UserService.InvalidResetLinkMessage, ex.Message);
        Assert.Equal("hash:senha-antiga-123", user.PasswordHash);
        _users.Verify(r => r.UpdateAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task ResetPassword_ShouldRefuse_WhenAccountIsInactive()
    {
        var (_, token) = StoredReset(Ana(status: 0));

        await Assert.ThrowsAsync<InvalidPasswordResetTokenException>(() => _sut.ResetPasswordAsync(token, "senha-nova-123"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("avabot_pwd_curto")]
    [InlineData("avabot_inv_0123456789012345678901234567890123456789012")]
    public async Task ResetPassword_ShouldRefuseMalformedTokens_WithoutQueryingTheDatabase(string token)
    {
        await Assert.ThrowsAsync<InvalidPasswordResetTokenException>(() => _sut.ResetPasswordAsync(token, "senha-nova-123"));

        _resets.Verify(r => r.GetByTokenHashAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResetPassword_ShouldRefuseUnknownToken()
    {
        await Assert.ThrowsAsync<InvalidPasswordResetTokenException>(
            () => _sut.ResetPasswordAsync(PasswordReset.GenerateToken(), "senha-nova-123"));
    }

    // ---------- Outros emails do UserService ----------

    [Fact]
    public async Task Register_ShouldSendTheVerificationCode_AndNotTheWelcome()
    {
        _users.Setup(r => r.EmailExistsAsync("ana@exemplo.com")).ReturnsAsync(false);
        _users.Setup(r => r.CreateAsync(It.IsAny<User>())).ReturnsAsync((User u) => { u.UserId = 7; return u; });

        var user = await _sut.RegisterAsync(new UserRegisterInfo { Name = "Ana", Email = "ana@exemplo.com", Password = "senha-123456" });

        // Feature 036 (R4): o cadastro envia o codigo; as boas-vindas saem so na primeira confirmacao.
        _verification.Verify(v => v.SendAsync(user), Times.Once);
        _emails.Verify(e => e.EnqueueWelcome(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task ChangePassword_ShouldEnqueuePasswordChanged()
    {
        var user = Ana();
        _users.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(user);

        await _sut.ChangePasswordAsync(7, "senha-antiga-123", "senha-nova-123");

        _emails.Verify(e => e.EnqueuePasswordChanged(user, It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task ChangePassword_ShouldNotEnqueue_WhenCurrentPasswordIsWrong()
    {
        _users.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(Ana());

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.ChangePasswordAsync(7, "errada", "senha-nova-123"));

        _emails.Verify(e => e.EnqueuePasswordChanged(It.IsAny<User>(), It.IsAny<DateTime>()), Times.Never);
    }
}
