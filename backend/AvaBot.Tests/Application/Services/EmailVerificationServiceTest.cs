using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services;

/// <summary>Feature 036 (T026): confirmacao do e-mail por codigo de 6 digitos (research R2 e R4).</summary>
public class EmailVerificationServiceTest
{
    private const long UserId = 7;

    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly InMemoryCodeRepository _codes = new();
    private readonly Mock<IEmailNotificationService> _emails = new();
    private readonly List<string> _sentCodes = new();
    private readonly EmailVerificationService _sut;

    public EmailVerificationServiceTest()
    {
        // Cada chamada devolve uma conta pendente nova, como o banco faria.
        _users.Setup(r => r.GetByIdAsync(UserId)).ReturnsAsync(() => Pending());
        _users.Setup(r => r.UpdateAsync(It.IsAny<User>())).ReturnsAsync((User u) => u);
        _users.Setup(r => r.MarkEmailVerifiedAsync(UserId, It.IsAny<DateTime>())).ReturnsAsync(true);
        _emails.Setup(e => e.EnqueueEmailVerification(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<int>()))
            .Callback<User, string, int>((_, code, _) => _sentCodes.Add(code))
            .Returns(true);

        _sut = new EmailVerificationService(_users.Object, _codes, _emails.Object, NullLogger<EmailVerificationService>.Instance);
    }

    private static User Pending(string email = "ana@exemplo.com") => new()
    {
        UserId = UserId,
        Name = "Ana",
        Email = email,
        PasswordHash = "hash:x",
        Status = 1,
        CreatedAt = DateTime.UtcNow
    };

    private static User Verified()
    {
        var user = Pending();
        user.EmailVerifiedAt = DateTime.UtcNow.AddDays(-1);
        return user;
    }

    private EmailVerificationCode Seed(string code, DateTime createdAt, DateTime? expiresAt = null, string email = "ana@exemplo.com")
    {
        return _codes.Add(new EmailVerificationCode
        {
            UserId = UserId,
            Email = email,
            CodeHash = EmailVerificationCode.ComputeHash(UserId, code),
            CreatedAt = createdAt,
            ExpiresAt = expiresAt ?? createdAt.AddMinutes(EmailVerificationCode.ValidityMinutes)
        });
    }

    private static string WrongCode(string right) => right == "000000" ? "111111" : "000000";

    // ---------- Geracao: so o hash ----------

    [Fact]
    public async Task SendAsync_ShouldStoreOnlyTheHash_AndNeverThePlainCode()
    {
        await _sut.SendAsync(Pending());

        var code = Assert.Single(_sentCodes);
        var stored = Assert.Single(_codes.All);
        Assert.True(EmailVerificationCode.HasExpectedFormat(code));
        Assert.Equal(EmailVerificationCode.ComputeHash(UserId, code), stored.CodeHash);
        Assert.DoesNotContain(code, stored.CodeHash);
        Assert.Equal(64, stored.CodeHash.Length);
        Assert.Equal("ana@exemplo.com", stored.Email);
        Assert.Equal(0, stored.Attempts);
    }

    [Fact]
    public async Task SendAsync_ShouldMakeTheCodeValidForFifteenMinutes()
    {
        var before = DateTime.UtcNow;

        var sent = await _sut.SendAsync(Pending());

        var stored = Assert.Single(_codes.All);
        Assert.InRange(stored.ExpiresAt, before.AddMinutes(15), DateTime.UtcNow.AddMinutes(15));
        Assert.Equal(DateTimeKind.Utc, sent.ExpiresAt!.Value.Kind);
        Assert.Equal(stored.ExpiresAt, sent.ExpiresAt.Value);
        Assert.InRange(sent.ResendAvailableAt, before.AddSeconds(60), DateTime.UtcNow.AddSeconds(60));
        _emails.Verify(e => e.EnqueueEmailVerification(It.IsAny<User>(), It.IsAny<string>(), 15), Times.Once);
    }

    [Fact]
    public async Task SendAsync_ShouldInvalidateThePreviousCode()
    {
        var previous = Seed("123456", DateTime.UtcNow.AddMinutes(-2));

        await _sut.SendAsync(Pending());

        Assert.NotNull(previous.InvalidatedAt);
        await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, "123456"));
    }

    [Fact]
    public async Task SendAsync_ShouldThrowAlreadyVerified_WhenTheAccountIsConfirmed()
    {
        await Assert.ThrowsAsync<EmailAlreadyVerifiedException>(() => _sut.SendAsync(Verified()));

        Assert.Empty(_codes.All);
        Assert.Empty(_sentCodes);
    }

    [Fact]
    public async Task SendAsync_ShouldNotStoreTheCode_WhenTheEmailIsNotEnqueued()
    {
        _emails.Setup(e => e.EnqueueEmailVerification(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<int>())).Returns(false);

        await Assert.ThrowsAsync<EmailVerificationSendFailedException>(() => _sut.SendAsync(Pending()));

        Assert.Empty(_codes.All);
    }

    [Fact]
    public async Task ResendAsync_ShouldStayAvailable_AfterAFailedEnqueue()
    {
        _emails.SetupSequence(e => e.EnqueueEmailVerification(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<int>()))
            .Returns(false)
            .Returns(true);

        await Assert.ThrowsAsync<EmailVerificationSendFailedException>(() => _sut.ResendAsync(UserId));
        var sent = await _sut.ResendAsync(UserId);

        Assert.NotNull(sent.ExpiresAt);
        Assert.Single(_codes.All);
    }

    // ---------- Validade de 15 minutos ----------

    [Fact]
    public async Task ConfirmAsync_ShouldConfirm_WhenTheCodeIsStillWithinFifteenMinutes()
    {
        var now = DateTime.UtcNow;
        Seed("482913", now.AddMinutes(-14), now.AddMinutes(1));

        var user = await _sut.ConfirmAsync(UserId, "482913");

        Assert.True(user.IsEmailVerified);
    }

    [Fact]
    public async Task ConfirmAsync_ShouldRefuse_WhenTheCodeHasExpired()
    {
        var now = DateTime.UtcNow;
        Seed("482913", now.AddMinutes(-16), now.AddMinutes(-1));

        var ex = await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, "482913"));

        Assert.Equal(EmailVerificationService.InvalidCodeMessage, ex.Message);
        Assert.Equal(0, ex.AttemptsLeft);
        Assert.True(ex.RequiresNewCode);
        _users.Verify(r => r.MarkEmailVerifiedAsync(It.IsAny<long>(), It.IsAny<DateTime>()), Times.Never);
    }

    // ---------- 5 tentativas ----------

    [Fact]
    public async Task ConfirmAsync_ShouldCountDownAttempts_AndInvalidateOnTheFifthWrongOne()
    {
        await _sut.SendAsync(Pending());
        var right = _sentCodes.Single();
        var wrong = WrongCode(right);

        for (var expectedLeft = 4; expectedLeft >= 1; expectedLeft--)
        {
            var ex = await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, wrong));
            Assert.Equal(expectedLeft, ex.AttemptsLeft);
            Assert.False(ex.RequiresNewCode);
        }

        var fifth = await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, wrong));
        Assert.Equal(0, fifth.AttemptsLeft);
        Assert.True(fifth.RequiresNewCode);
        Assert.NotNull(_codes.All.Single().InvalidatedAt);

        // Invalidado: nem o codigo certo vale mais.
        var afterwards = await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, right));
        Assert.True(afterwards.RequiresNewCode);
        _users.Verify(r => r.MarkEmailVerifiedAsync(It.IsAny<long>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task ConfirmAsync_ShouldCountAnAttempt_WhenTheCodeHasAnInvalidFormat()
    {
        await _sut.SendAsync(Pending());

        var ex = await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, "abc"));

        Assert.Equal(4, ex.AttemptsLeft);
        Assert.Equal(1, _codes.All.Single().Attempts);
    }

    // ---------- Uso unico ----------

    [Fact]
    public async Task ConfirmAsync_ShouldAcceptTheCodeOnlyOnce()
    {
        await _sut.SendAsync(Pending());
        var code = _sentCodes.Single();

        await _sut.ConfirmAsync(UserId, code);
        Assert.NotNull(_codes.All.Single().UsedAt);

        // A conta ainda pendente (GetByIdAsync devolve pendente) nao pode reutilizar o mesmo codigo.
        var ex = await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, code));
        Assert.True(ex.RequiresNewCode);
    }

    [Fact]
    public async Task ConfirmAsync_ShouldReturnTheUserWithoutChanges_WhenAlreadyVerified()
    {
        _users.Setup(r => r.GetByIdAsync(UserId)).ReturnsAsync(Verified());

        var user = await _sut.ConfirmAsync(UserId, "123456");

        Assert.True(user.IsEmailVerified);
        _users.Verify(r => r.MarkEmailVerifiedAsync(It.IsAny<long>(), It.IsAny<DateTime>()), Times.Never);
        _emails.Verify(e => e.EnqueueWelcome(It.IsAny<User>()), Times.Never);
    }

    // ---------- Limites de envio (429) ----------

    [Fact]
    public async Task ResendAsync_ShouldBeRateLimited_BeforeSixtySeconds()
    {
        await _sut.ResendAsync(UserId);
        var firstCreatedAt = _codes.All.Single().CreatedAt;

        var ex = await Assert.ThrowsAsync<EmailVerificationRateLimitException>(() => _sut.ResendAsync(UserId));

        Assert.Equal(EmailVerificationService.WaitToResendMessage, ex.Message);
        Assert.Equal(firstCreatedAt.AddSeconds(60), ex.ResendAvailableAt);
        Assert.Equal(DateTimeKind.Utc, ex.ResendAvailableAt.Kind);
        Assert.Single(_codes.All);
        Assert.Single(_sentCodes);
    }

    [Fact]
    public async Task ResendAsync_ShouldBeAllowed_AfterSixtySeconds()
    {
        Seed("123456", DateTime.UtcNow.AddSeconds(-61));

        await _sut.ResendAsync(UserId);

        Assert.Equal(2, _codes.All.Count);
    }

    [Fact]
    public async Task ResendAsync_ShouldBeRateLimited_AfterFiveSendsInAnHour()
    {
        var now = DateTime.UtcNow;
        var first = now.AddMinutes(-50);
        Seed("100001", first);
        Seed("100002", now.AddMinutes(-40));
        Seed("100003", now.AddMinutes(-30));
        Seed("100004", now.AddMinutes(-20));
        Seed("100005", now.AddMinutes(-10));

        var ex = await Assert.ThrowsAsync<EmailVerificationRateLimitException>(() => _sut.ResendAsync(UserId));

        Assert.Equal(EmailVerificationService.TooManySendsMessage, ex.Message);
        Assert.Equal(first.AddHours(1), ex.ResendAvailableAt);
        Assert.Empty(_sentCodes);
    }

    [Fact]
    public async Task ResendAsync_ShouldBeAllowed_WithFourSendsInTheLastHour()
    {
        var now = DateTime.UtcNow;
        Seed("100000", now.AddMinutes(-70));
        Seed("100001", now.AddMinutes(-40));
        Seed("100002", now.AddMinutes(-30));
        Seed("100003", now.AddMinutes(-20));
        Seed("100004", now.AddMinutes(-10));

        await _sut.ResendAsync(UserId);

        Assert.Single(_sentCodes);
    }

    // ---------- Troca de e-mail ----------

    [Fact]
    public async Task ChangeEmailAsync_ShouldThrowEmailInUse_WhenAnotherAccountHasIt()
    {
        _users.Setup(r => r.EmailExistsAsync("bia@exemplo.com")).ReturnsAsync(true);

        var ex = await Assert.ThrowsAsync<EmailInUseException>(() => _sut.ChangeEmailAsync(UserId, " Bia@Exemplo.com "));

        Assert.Equal(EmailVerificationService.EmailInUseMessage, ex.Message);
        _users.Verify(r => r.UpdateAsync(It.IsAny<User>()), Times.Never);
        Assert.Empty(_sentCodes);
    }

    [Fact]
    public async Task ChangeEmailAsync_ShouldInvalidateThePreviousCode_AndSendToTheNewEmail()
    {
        var previous = Seed("123456", DateTime.UtcNow.AddMinutes(-2));
        _users.Setup(r => r.EmailExistsAsync("bia@exemplo.com")).ReturnsAsync(false);

        var result = await _sut.ChangeEmailAsync(UserId, " Bia@Exemplo.com ");

        Assert.Equal("bia@exemplo.com", result.User.Email);
        Assert.NotNull(previous.InvalidatedAt);
        var current = _codes.All.Single(c => c.InvalidatedAt == null);
        Assert.Equal("bia@exemplo.com", current.Email);
        _emails.Verify(e => e.EnqueueEmailVerification(It.Is<User>(u => u.Email == "bia@exemplo.com"), It.IsAny<string>(), 15), Times.Once);
        _users.Verify(r => r.UpdateAsync(It.Is<User>(u => u.Email == "bia@exemplo.com")), Times.Once);
    }

    [Fact]
    public async Task ChangeEmailAsync_ShouldNotChangeTheEmail_WhenRateLimited()
    {
        Seed("123456", DateTime.UtcNow.AddSeconds(-10));
        _users.Setup(r => r.EmailExistsAsync("bia@exemplo.com")).ReturnsAsync(false);

        await Assert.ThrowsAsync<EmailVerificationRateLimitException>(() => _sut.ChangeEmailAsync(UserId, "bia@exemplo.com"));

        _users.Verify(r => r.UpdateAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task ChangeEmailAsync_ShouldThrowAlreadyVerified_WhenTheAccountIsConfirmed()
    {
        _users.Setup(r => r.GetByIdAsync(UserId)).ReturnsAsync(Verified());

        await Assert.ThrowsAsync<EmailAlreadyVerifiedException>(() => _sut.ChangeEmailAsync(UserId, "bia@exemplo.com"));
    }

    [Fact]
    public async Task ConfirmAsync_ShouldRefuseACodeSentToAnotherEmail()
    {
        var old = Seed("123456", DateTime.UtcNow.AddMinutes(-1), email: "velho@exemplo.com");

        var ex = await Assert.ThrowsAsync<InvalidEmailVerificationCodeException>(() => _sut.ConfirmAsync(UserId, "123456"));

        Assert.True(ex.RequiresNewCode);
        Assert.NotNull(old.InvalidatedAt);
    }

    // ---------- Boas-vindas so na primeira confirmacao ----------

    [Fact]
    public async Task ConfirmAsync_ShouldEnqueueTheWelcome_OnTheFirstConfirmation()
    {
        await _sut.SendAsync(Pending());

        var user = await _sut.ConfirmAsync(UserId, _sentCodes.Single());

        Assert.True(user.IsEmailVerified);
        _emails.Verify(e => e.EnqueueWelcome(user), Times.Once);
    }

    [Fact]
    public async Task ConfirmAsync_ShouldNotEnqueueTheWelcome_WhenAnotherRequestConfirmedFirst()
    {
        _users.Setup(r => r.MarkEmailVerifiedAsync(UserId, It.IsAny<DateTime>())).ReturnsAsync(false);
        await _sut.SendAsync(Pending());

        await _sut.ConfirmAsync(UserId, _sentCodes.Single());

        _emails.Verify(e => e.EnqueueWelcome(It.IsAny<User>()), Times.Never);
    }

    // ---------- Situacao ----------

    [Fact]
    public async Task GetStatusAsync_ShouldReportTheCooldownAndTheCurrentCode()
    {
        var code = Seed("123456", DateTime.UtcNow.AddSeconds(-10));

        var status = await _sut.GetStatusAsync(UserId);

        Assert.False(status.EmailVerified);
        Assert.Equal("ana@exemplo.com", status.Email);
        Assert.Equal(code.CreatedAt.AddSeconds(60), status.ResendAvailableAt);
        Assert.Equal(code.ExpiresAt, status.ExpiresAt);
    }

    /// <summary>Repositorio em memoria com a mesma semantica das consultas do EF.</summary>
    private sealed class InMemoryCodeRepository : IEmailVerificationCodeRepository<EmailVerificationCode>
    {
        private long _nextId = 1;
        public List<EmailVerificationCode> All { get; } = new();

        public EmailVerificationCode Add(EmailVerificationCode code)
        {
            code.EmailVerificationCodeId = _nextId++;
            All.Add(code);
            return code;
        }

        public Task<EmailVerificationCode> CreateAsync(EmailVerificationCode code) => Task.FromResult(Add(code));

        public Task<EmailVerificationCode?> GetCurrentAsync(long userId, DateTime now) =>
            Task.FromResult(All.Where(c => c.UserId == userId && c.IsCurrentAt(now))
                .OrderByDescending(c => c.CreatedAt).FirstOrDefault());

        public Task<EmailVerificationCode?> GetLastAsync(long userId) =>
            Task.FromResult(All.Where(c => c.UserId == userId).OrderByDescending(c => c.CreatedAt).FirstOrDefault());

        public Task<int> CountSinceAsync(long userId, DateTime since) =>
            Task.FromResult(All.Count(c => c.UserId == userId && c.CreatedAt >= since));

        public Task<DateTime?> GetFirstCreatedSinceAsync(long userId, DateTime since) =>
            Task.FromResult(All.Where(c => c.UserId == userId && c.CreatedAt >= since)
                .Select(c => (DateTime?)c.CreatedAt).OrderBy(d => d).FirstOrDefault());

        public Task InvalidateOpenAsync(long userId, DateTime now)
        {
            foreach (var c in All.Where(c => c.UserId == userId && c.UsedAt == null && c.InvalidatedAt == null))
                c.InvalidatedAt = now;
            return Task.CompletedTask;
        }

        public Task<EmailVerificationCode> UpdateAsync(EmailVerificationCode code) => Task.FromResult(code);
    }
}
