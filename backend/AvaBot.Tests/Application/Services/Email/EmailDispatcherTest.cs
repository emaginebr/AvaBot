using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using AvaBot.Application.Services.Email;
using AvaBot.DTO.MailerSend;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.Application.Services.Email;

/// <summary>Feature 025: envio, envio desligado, novas tentativas e fila.</summary>
public class EmailDispatcherTest
{
    private const string ResetToken = "avabot_pwd_SEGREDO-DO-LINK-0000000000000000000000000000";

    private readonly Mock<IMailerSendAppService> _mailerSend = new();
    private readonly CapturingLogger<EmailDispatcher> _logger = new();

    private EmailDispatcher Dispatcher(string apiToken = "mlsn.token-de-teste", string replyTo = "")
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://avabot.net"
        }).Build();
        var renderer = new EmailTemplateRenderer(config, new EmailLinkBuilder(config));
        var settings = Options.Create(new MailerSendSettings
        {
            ApiToken = apiToken,
            FromEmail = "nao-responda@avabot.net",
            FromName = "AvaBot",
            ReplyToEmail = replyTo
        });
        return new EmailDispatcher(_mailerSend.Object, renderer, settings, _logger);
    }

    private static EmailMessage ResetMessage() => new(EmailTemplate.PasswordReset, "ana@exemplo.com", "Ana <Souza>",
        new Dictionary<string, string>
        {
            ["userName"] = "Ana",
            ["resetUrl"] = "https://avabot.net/redefinir-senha#" + ResetToken,
            ["validityMinutes"] = "60"
        }, UserId: 7);

    private static readonly Func<TimeSpan, CancellationToken, Task> NoDelay = (_, _) => Task.CompletedTask;

    [Fact]
    public async Task Send_ShouldReturnDisabled_WithoutCallingTheProvider_WhenTokenIsEmpty()
    {
        var outcome = await Dispatcher(apiToken: "").SendAsync(ResetMessage());

        Assert.Equal(EmailSendOutcome.Disabled, outcome);
        _mailerSend.Verify(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains(_logger.Messages, m => m.Contains("envio desligado") && m.Contains("userId=7"));
        Assert.DoesNotContain(_logger.Messages, m => m.Contains(ResetToken));
    }

    [Fact]
    public async Task Send_ShouldSendOneRecipient_WithRenderedContent()
    {
        MailerSendEmailInfo? sent = null;
        _mailerSend.Setup(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()))
            .Callback<MailerSendEmailInfo, CancellationToken>((e, _) => sent = e)
            .ReturnsAsync(new MailerSendResult { MessageId = "msg-1" });

        var outcome = await Dispatcher(replyTo: "suporte@avabot.net").SendAsync(ResetMessage());

        Assert.Equal(EmailSendOutcome.Sent, outcome);
        Assert.NotNull(sent);
        var to = Assert.Single(sent!.To);
        Assert.Equal("ana@exemplo.com", to.Email);
        Assert.Equal("Ana Souza", to.Name);
        Assert.Equal("nao-responda@avabot.net", sent.From!.Email);
        Assert.Equal("suporte@avabot.net", sent.ReplyTo!.Email);
        Assert.Equal("Redefina sua senha do AvaBot", sent.Subject);
        Assert.Contains(ResetToken, sent.Html);
        Assert.Contains(ResetToken, sent.Text);
        Assert.Contains(_logger.Messages, m => m.Contains("msg-1"));
        Assert.DoesNotContain(_logger.Messages, m => m.Contains(ResetToken) || m.Contains("ana@exemplo.com"));
    }

    [Fact]
    public async Task Send_ShouldOmitReplyTo_WhenNotConfigured()
    {
        MailerSendEmailInfo? sent = null;
        _mailerSend.Setup(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()))
            .Callback<MailerSendEmailInfo, CancellationToken>((e, _) => sent = e)
            .ReturnsAsync(new MailerSendResult());

        await Dispatcher().SendAsync(ResetMessage());

        Assert.Null(sent!.ReplyTo);
    }

    [Fact]
    public async Task Send_ShouldReturnFailed_WhenProviderFails()
    {
        _mailerSend.Setup(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MailerSendException("MailerSend: dados inválidos.", (HttpStatusCode)422));

        var outcome = await Dispatcher().SendAsync(ResetMessage());

        Assert.Equal(EmailSendOutcome.Failed, outcome);
        _mailerSend.Verify(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Send_ShouldReturnFailed_WhenRecipientIsSuppressed()
    {
        _mailerSend.Setup(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MailerSendResult { AllSuppressed = true });

        Assert.Equal(EmailSendOutcome.Failed, await Dispatcher().SendAsync(ResetMessage()));
    }

    [Fact]
    public async Task Send_ShouldReturnFailed_WhenTemplateFieldIsMissing()
    {
        var message = new EmailMessage(EmailTemplate.PasswordReset, "ana@exemplo.com", "Ana",
            new Dictionary<string, string> { ["userName"] = "Ana" }, 7);

        Assert.Equal(EmailSendOutcome.Failed, await Dispatcher().SendAsync(message));
        _mailerSend.Verify(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Deliver_ShouldRetryTransientFailures_UpToThreeTimes()
    {
        _mailerSend.Setup(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MailerSendException("MailerSend: HTTP 503", HttpStatusCode.ServiceUnavailable));
        var waits = new List<TimeSpan>();

        var outcome = await Dispatcher().DeliverAsync(ResetMessage(), 3,
            (wait, _) => { waits.Add(wait); return Task.CompletedTask; }, CancellationToken.None);

        Assert.Equal(EmailSendOutcome.Failed, outcome);
        _mailerSend.Verify(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        Assert.Equal(new[] { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5) }, waits);
    }

    [Fact]
    public async Task Deliver_ShouldRespectRetryAfter_CappedAtSixtySeconds()
    {
        _mailerSend.SetupSequence(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MailerSendException("limite", (HttpStatusCode)429, retryAfterSeconds: 300))
            .ReturnsAsync(new MailerSendResult { MessageId = "msg-2" });
        var waits = new List<TimeSpan>();

        var outcome = await Dispatcher().DeliverAsync(ResetMessage(), 3,
            (wait, _) => { waits.Add(wait); return Task.CompletedTask; }, CancellationToken.None);

        Assert.Equal(EmailSendOutcome.Sent, outcome);
        Assert.Equal(new[] { TimeSpan.FromSeconds(60) }, waits);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(422)]
    public async Task Deliver_ShouldNotRetry_PermanentFailures(int status)
    {
        _mailerSend.Setup(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MailerSendException("falha", (HttpStatusCode)status));

        var outcome = await Dispatcher().DeliverAsync(ResetMessage(), 3, NoDelay, CancellationToken.None);

        Assert.Equal(EmailSendOutcome.Failed, outcome);
        _mailerSend.Verify(m => m.SendAsync(It.IsAny<MailerSendEmailInfo>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Queue_ShouldDropWithoutThrowing_WhenFull()
    {
        var queue = new EmailQueue(NullLogger<EmailQueue>.Instance, capacity: 1);

        Assert.True(queue.TryEnqueue(ResetMessage()));
        Assert.False(queue.TryEnqueue(ResetMessage()));
    }

    /// <summary>Guarda as mensagens formatadas para conferir o que vai para o log.</summary>
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
