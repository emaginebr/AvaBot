using AvaBot.Application.Services.Email;
using Xunit;
using Moq;
using Microsoft.Extensions.Logging.Abstractions;
using AvaBot.Application.Services;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services;

public class AgentInviteServiceTest
{
    private const long AgentId = 10;
    private const long MemberId = 7;
    private const long InviteeId = 8;

    private readonly Mock<IAgentRepository<Agent>> _agents = new();
    private readonly Mock<IAgentMemberRepository<AgentMember>> _members = new();
    private readonly Mock<IAgentInviteRepository<AgentInvite>> _invites = new();
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<ISecretProtector> _protector = new();
    private readonly Mock<IEmailNotificationService> _emails = new();
    private readonly AgentInviteService _sut;
    private readonly Agent _agent = new() { AgentId = AgentId, Name = "Vendas", OwnerUserId = MemberId };

    public AgentInviteServiceTest()
    {
        _protector.Setup(p => p.Protect(It.IsAny<string>())).Returns((string s) => "enc:" + s);
        _protector.Setup(p => p.Unprotect(It.IsAny<string>())).Returns((string s) => s["enc:".Length..]);
        _agents.Setup(a => a.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(_agent);
        _invites.Setup(i => i.AddAsync(It.IsAny<AgentInvite>())).ReturnsAsync((AgentInvite i) => { i.AgentInviteId = 1; return i; });
        _invites.Setup(i => i.UpdateAsync(It.IsAny<AgentInvite>())).ReturnsAsync((AgentInvite i) => i);
        _users.Setup(u => u.GetByIdAsync(MemberId)).ReturnsAsync(new User { UserId = MemberId, Name = "Bia", Email = "bia@x.com", Status = 1 });
        _emails.Setup(e => e.SendAgentInviteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EmailSendOutcome.Sent);
        _sut = new AgentInviteService(_agents.Object, _members.Object, _invites.Object, _users.Object,
            _protector.Object, _emails.Object, NullLogger<AgentInviteService>.Instance);
    }

    private (AgentInvite Invite, string Token) StoredInvite(string email = "ana@x.com",
        AgentInviteStatus status = AgentInviteStatus.Pending, int expiresInDays = 7)
    {
        var token = AgentInvite.GenerateToken();
        var invite = new AgentInvite
        {
            AgentInviteId = 5,
            AgentId = AgentId,
            Agent = _agent,
            Email = email,
            InvitedByUserId = MemberId,
            TokenHash = AgentInvite.ComputeHash(token),
            TokenEncrypted = status == AgentInviteStatus.Pending ? "enc:" + token : null,
            Status = status,
            ExpiresAt = DateTime.UtcNow.AddDays(expiresInDays)
        };
        _invites.Setup(i => i.GetByTokenHashAsync(invite.TokenHash)).ReturnsAsync(invite);
        return (invite, token);
    }

    [Fact]
    public async Task Create_ShouldStoreHashAndEncryptedToken_AndNormalizeEmail()
    {
        var (invite, token, created, _) = await _sut.CreateAsync(AgentId, MemberId, "  Ana@X.com ");

        Assert.True(created);
        Assert.True(AgentInvite.HasExpectedFormat(token));
        Assert.Equal("ana@x.com", invite.Email);
        Assert.Equal(AgentInvite.ComputeHash(token), invite.TokenHash);
        Assert.Equal("enc:" + token, invite.TokenEncrypted);
        Assert.Equal(MemberId, invite.InvitedByUserId);
        Assert.InRange(invite.ExpiresAt, DateTime.UtcNow.AddDays(6.9), DateTime.UtcNow.AddDays(7.1));
    }

    [Fact]
    public async Task Create_ShouldReturnNotFound_WhenCallerIsNotMember()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.CreateAsync(AgentId, 999, "ana@x.com"));
        _invites.Verify(i => i.AddAsync(It.IsAny<AgentInvite>()), Times.Never);
    }

    [Fact]
    public async Task Create_ShouldRefuse_WhenPersonIsAlreadyMember()
    {
        _users.Setup(u => u.GetByEmailAsync("ana@x.com")).ReturnsAsync(new User { UserId = InviteeId, Email = "ana@x.com" });
        _members.Setup(m => m.IsMemberAsync(AgentId, InviteeId)).ReturnsAsync(true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.CreateAsync(AgentId, MemberId, "ana@x.com"));
        Assert.Equal(AgentInviteService.AlreadyMemberMessage, ex.Message);
    }

    [Fact]
    public async Task Create_ShouldRenewPendingInvite_AndReturnSameToken()
    {
        var (pending, token) = StoredInvite(expiresInDays: 1);
        _invites.Setup(i => i.GetPendingAsync(AgentId, "ana@x.com")).ReturnsAsync(pending);

        var (invite, returnedToken, created, _) = await _sut.CreateAsync(AgentId, MemberId, "ana@x.com");

        Assert.False(created);
        Assert.Same(pending, invite);
        Assert.Equal(token, returnedToken);
        Assert.True(invite.ExpiresAt > DateTime.UtcNow.AddDays(6.9));
        _invites.Verify(i => i.AddAsync(It.IsAny<AgentInvite>()), Times.Never);
    }

    [Fact]
    public async Task Create_ShouldCancelExpiredPending_AndCreateNew()
    {
        var (expired, _) = StoredInvite(expiresInDays: -1);
        _invites.Setup(i => i.GetPendingAsync(AgentId, "ana@x.com")).ReturnsAsync(expired);

        var (_, _, created, _) = await _sut.CreateAsync(AgentId, MemberId, "ana@x.com");

        Assert.True(created);
        Assert.Equal(AgentInviteStatus.Cancelled, expired.Status);
        Assert.Null(expired.TokenEncrypted);
    }

    [Fact]
    public async Task ListPending_ShouldReturnDecryptedTokens()
    {
        var (invite, token) = StoredInvite();
        _invites.Setup(i => i.ListPendingByAgentAsync(AgentId, It.IsAny<DateTime>())).ReturnsAsync(new List<AgentInvite> { invite });

        var list = await _sut.ListPendingAsync(AgentId, MemberId);

        Assert.Equal(token, Assert.Single(list).Token);
    }

    [Theory]
    [InlineData("nao-e-token")]
    [InlineData("avabot_inv_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Preview_ShouldFailWithGenericMessage_ForUnknownTokens(string token)
    {
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.GetPreviewAsync(token));
        Assert.Equal(AgentInviteService.InvalidInviteMessage, ex.Message);
    }

    [Theory]
    [InlineData(AgentInviteStatus.Accepted, 7)]
    [InlineData(AgentInviteStatus.Cancelled, 7)]
    [InlineData(AgentInviteStatus.Pending, -1)]
    public async Task Preview_ShouldFailWithGenericMessage_WhenInviteIsNoLongerPending(AgentInviteStatus status, int expiresInDays)
    {
        var (_, token) = StoredInvite(status: status, expiresInDays: expiresInDays);

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.GetPreviewAsync(token));
        Assert.Equal(AgentInviteService.InvalidInviteMessage, ex.Message);
    }

    [Fact]
    public async Task Preview_ShouldReturnInvite_WhenValid()
    {
        var (invite, token) = StoredInvite();

        Assert.Same(invite, await _sut.GetPreviewAsync(token));
    }

    [Fact]
    public async Task Accept_ShouldAddMember_AndCloseInvite()
    {
        var (invite, token) = StoredInvite();
        _users.Setup(u => u.GetByIdAsync(InviteeId)).ReturnsAsync(new User { UserId = InviteeId, Email = " ANA@x.com", Status = 1 });
        _agents.Setup(a => a.GetByIdAsync(AgentId, InviteeId)).ReturnsAsync(_agent);

        var agent = await _sut.AcceptAsync(token, InviteeId);

        Assert.Same(_agent, agent);
        _members.Verify(m => m.AddAsync(It.Is<AgentMember>(x =>
            x.AgentId == AgentId && x.UserId == InviteeId && x.InvitedByUserId == MemberId)), Times.Once);
        Assert.Equal(AgentInviteStatus.Accepted, invite.Status);
        Assert.Equal(InviteeId, invite.AcceptedByUserId);
        Assert.NotNull(invite.AcceptedAt);
        Assert.Null(invite.TokenEncrypted);
    }

    [Fact]
    public async Task Accept_ShouldRefuse_WhenEmailDiffers()
    {
        var (invite, token) = StoredInvite();
        _users.Setup(u => u.GetByIdAsync(InviteeId)).ReturnsAsync(new User { UserId = InviteeId, Email = "bia@x.com", Status = 1 });

        await Assert.ThrowsAsync<AgentInviteEmailMismatchException>(() => _sut.AcceptAsync(token, InviteeId));
        Assert.Equal(AgentInviteStatus.Pending, invite.Status);
        _members.Verify(m => m.AddAsync(It.IsAny<AgentMember>()), Times.Never);
    }

    [Fact]
    public async Task Accept_ShouldBeIdempotent_WhenAlreadyMember()
    {
        var (invite, token) = StoredInvite();
        _users.Setup(u => u.GetByIdAsync(InviteeId)).ReturnsAsync(new User { UserId = InviteeId, Email = "ana@x.com", Status = 1 });
        _members.Setup(m => m.IsMemberAsync(AgentId, InviteeId)).ReturnsAsync(true);
        _agents.Setup(a => a.GetByIdAsync(AgentId, InviteeId)).ReturnsAsync(_agent);

        await _sut.AcceptAsync(token, InviteeId);

        _members.Verify(m => m.AddAsync(It.IsAny<AgentMember>()), Times.Never);
        Assert.Equal(AgentInviteStatus.Accepted, invite.Status);
    }

    [Fact]
    public async Task Accept_ShouldRefuse_WhenUserIsInactive()
    {
        var (_, token) = StoredInvite();
        _users.Setup(u => u.GetByIdAsync(InviteeId)).ReturnsAsync(new User { UserId = InviteeId, Email = "ana@x.com", Status = 0 });

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.AcceptAsync(token, InviteeId));
    }

    [Fact]
    public async Task Cancel_ShouldCloseInvite()
    {
        var (invite, _) = StoredInvite();
        _invites.Setup(i => i.GetByIdAsync(AgentId, invite.AgentInviteId)).ReturnsAsync(invite);

        await _sut.CancelAsync(AgentId, invite.AgentInviteId, MemberId);

        Assert.Equal(AgentInviteStatus.Cancelled, invite.Status);
        Assert.Null(invite.TokenEncrypted);
    }

    [Fact]
    public async Task Cancel_ShouldReturnNotFound_WhenInviteIsNotPending()
    {
        var (invite, _) = StoredInvite(status: AgentInviteStatus.Accepted);
        _invites.Setup(i => i.GetByIdAsync(AgentId, invite.AgentInviteId)).ReturnsAsync(invite);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.CancelAsync(AgentId, invite.AgentInviteId, MemberId));
    }

    // ---- Feature 025: email do convite ----

    [Fact]
    public async Task Create_ShouldSendInviteEmail_WithTokenAgentAndInviter()
    {
        var (invite, token, _, outcome) = await _sut.CreateAsync(AgentId, MemberId, "Ana@X.com");

        Assert.Equal(EmailSendOutcome.Sent, outcome);
        _emails.Verify(e => e.SendAgentInviteAsync("ana@x.com", "Vendas", "Bia", token, invite.ExpiresAt,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_ShouldResendEmailWithSameToken_WhenRenewing()
    {
        var (pending, token) = StoredInvite(expiresInDays: 1);
        _invites.Setup(i => i.GetPendingAsync(AgentId, "ana@x.com")).ReturnsAsync(pending);

        var (_, returnedToken, created, outcome) = await _sut.CreateAsync(AgentId, MemberId, "ana@x.com");

        Assert.False(created);
        Assert.Equal(token, returnedToken);
        Assert.Equal(EmailSendOutcome.Sent, outcome);
        _emails.Verify(e => e.SendAgentInviteAsync("ana@x.com", "Vendas", "Bia", token, It.IsAny<DateTime>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(EmailSendOutcome.Failed)]
    [InlineData(EmailSendOutcome.Disabled)]
    public async Task Create_ShouldKeepInvite_WhenEmailIsNotSent(EmailSendOutcome emailOutcome)
    {
        _emails.Setup(e => e.SendAgentInviteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(emailOutcome);

        var (invite, _, created, outcome) = await _sut.CreateAsync(AgentId, MemberId, "ana@x.com");

        Assert.True(created);
        Assert.Equal(emailOutcome, outcome);
        Assert.Equal(AgentInviteStatus.Pending, invite.Status);
        _invites.Verify(i => i.AddAsync(It.IsAny<AgentInvite>()), Times.Once);
        _invites.Verify(i => i.UpdateAsync(It.IsAny<AgentInvite>()), Times.Never);
    }

    [Fact]
    public async Task Accept_ShouldNotifyInviter()
    {
        var (invite, token) = StoredInvite();
        var inviter = new User { UserId = MemberId, Name = "Bia", Email = "bia@x.com", Status = 1 };
        invite.InvitedBy = inviter;
        var invitee = new User { UserId = InviteeId, Name = "Ana", Email = "ana@x.com", Status = 1 };
        _users.Setup(u => u.GetByIdAsync(InviteeId)).ReturnsAsync(invitee);
        _agents.Setup(a => a.GetByIdAsync(AgentId, InviteeId)).ReturnsAsync(_agent);

        await _sut.AcceptAsync(token, InviteeId);

        _emails.Verify(e => e.EnqueueInviteAccepted(inviter, invitee, "Vendas"), Times.Once);
    }
}
