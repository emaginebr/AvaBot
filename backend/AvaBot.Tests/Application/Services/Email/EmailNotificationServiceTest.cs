using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.Email;

/// <summary>Feature 025: destinatarios e campos de cada email.</summary>
public class EmailNotificationServiceTest
{
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IAgentMemberRepository<AgentMember>> _members = new();
    private readonly Mock<IMailerSendAppService> _mailerSend = new();
    private readonly EmailQueue _queue = new(NullLogger<EmailQueue>.Instance);
    private readonly EmailNotificationService _sut;

    private static readonly User Owner = new() { UserId = 7, Name = "Ana", Email = "ana@x.com", Status = 1 };
    private static readonly User Member = new() { UserId = 8, Name = "Bia", Email = "bia@x.com", Status = 1 };
    private static readonly User Inactive = new() { UserId = 9, Name = "Caio", Email = "caio@x.com", Status = 0 };
    private readonly Agent _agent = new() { AgentId = 12, Name = "Suporte", OwnerUserId = 7 };

    public EmailNotificationServiceTest()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://homolog.avabot.net"
        }).Build();
        var links = new EmailLinkBuilder(config);
        var dispatcher = new EmailDispatcher(_mailerSend.Object, new EmailTemplateRenderer(config, links),
            Options.Create(new MailerSendSettings()), NullLogger<EmailDispatcher>.Instance);
        _users.Setup(u => u.GetByIdAsync(7)).ReturnsAsync(Owner);
        _users.Setup(u => u.GetByIdAsync(8)).ReturnsAsync(Member);
        _sut = new EmailNotificationService(_queue, dispatcher, links, _users.Object, _members.Object,
            NullLogger<EmailNotificationService>.Instance);
    }

    private List<EmailMessage> Drain()
    {
        var list = new List<EmailMessage>();
        while (_queue.Reader.TryRead(out var message))
            list.Add(message);
        return list;
    }

    [Fact]
    public async Task AgentSuspended_ShouldSendOneEmailPerActiveMember()
    {
        _members.Setup(m => m.ListByAgentAsync(12)).ReturnsAsync(new List<AgentMember>
        {
            new() { AgentId = 12, UserId = 7, User = Owner },
            new() { AgentId = 12, UserId = 8, User = Member },
            new() { AgentId = 12, UserId = 9, User = Inactive }
        });

        await _sut.NotifyAgentStatusChangedAsync(_agent, 7, active: false, DateTime.UtcNow);

        var messages = Drain();
        Assert.Equal(new[] { "ana@x.com", "bia@x.com" }, messages.Select(m => m.ToEmail));
        Assert.All(messages, m =>
        {
            Assert.Equal(EmailTemplate.AgentSuspended, m.Template);
            Assert.Equal("Suporte", m.Fields["agentName"]);
            Assert.Equal("Ana", m.Fields["actorName"]);
            Assert.Equal("https://homolog.avabot.net/admin/settings", m.Fields["settingsUrl"]);
        });
    }

    [Fact]
    public async Task AgentReactivated_ShouldUseReactivatedTemplate()
    {
        _members.Setup(m => m.ListByAgentAsync(12)).ReturnsAsync(new List<AgentMember> { new() { UserId = 7, User = Owner } });

        await _sut.NotifyAgentStatusChangedAsync(_agent, 7, active: true, DateTime.UtcNow);

        Assert.Equal(EmailTemplate.AgentReactivated, Assert.Single(Drain()).Template);
    }

    [Fact]
    public async Task AgentStatus_ShouldNotThrow_WhenRepositoryFails()
    {
        _members.Setup(m => m.ListByAgentAsync(12)).ThrowsAsync(new InvalidOperationException("banco fora"));

        await _sut.NotifyAgentStatusChangedAsync(_agent, 7, active: false, DateTime.UtcNow);

        Assert.Empty(Drain());
    }

    [Fact]
    public async Task MemberRemoved_ShouldGoToRemovedMember()
    {
        await _sut.NotifyMemberRemovedAsync(_agent, 8, 7);

        var message = Assert.Single(Drain());
        Assert.Equal(EmailTemplate.MemberRemoved, message.Template);
        Assert.Equal("bia@x.com", message.ToEmail);
        Assert.Equal("Ana", message.Fields["actorName"]);
    }

    [Fact]
    public async Task MemberLeft_ShouldGoToOwner()
    {
        await _sut.NotifyMemberLeftAsync(_agent, 8);

        var message = Assert.Single(Drain());
        Assert.Equal(EmailTemplate.MemberLeft, message.Template);
        Assert.Equal("ana@x.com", message.ToEmail);
        Assert.Equal("Bia", message.Fields["memberName"]);
        Assert.Equal("https://homolog.avabot.net/admin/members", message.Fields["membersUrl"]);
    }

    [Fact]
    public void PasswordReset_ShouldPutTokenInLinkFragment()
    {
        _sut.EnqueuePasswordReset(Owner, "avabot_pwd_abc", 60);

        var message = Assert.Single(Drain());
        Assert.Equal("https://homolog.avabot.net/redefinir-senha#avabot_pwd_abc", message.Fields["resetUrl"]);
        Assert.Equal("60", message.Fields["validityMinutes"]);
        Assert.Equal(7, message.UserId);
    }

    [Fact]
    public void Enqueue_ShouldSkipInactiveAccounts()
    {
        _sut.EnqueueWelcome(Inactive);
        _sut.EnqueueInviteAccepted(Inactive, Member, "Suporte");

        Assert.Empty(Drain());
    }

    [Fact]
    public async Task AgentInvite_ShouldReturnDisabled_WhenSendingIsOff()
    {
        var outcome = await _sut.SendAgentInviteAsync("nova@x.com", "Suporte", "Ana", "avabot_inv_abc", DateTime.UtcNow.AddDays(7));

        Assert.Equal(EmailSendOutcome.Disabled, outcome);
        Assert.Empty(Drain());
    }
}
