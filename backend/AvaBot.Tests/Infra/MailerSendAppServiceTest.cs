using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using AvaBot.DTO.MailerSend;
using AvaBot.DTO.Settings;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Tests.Infra;

/// <summary>Feature 025: cliente da MailerSend com um HttpMessageHandler falso.</summary>
public class MailerSendAppServiceTest
{
    private const string ApiToken = "mlsn.token-de-teste";

    private static MailerSendEmailInfo Email() => new()
    {
        To = new List<MailerSendRecipientInfo> { new() { Email = "ana@x.com", Name = "Ana" } },
        Subject = "Assunto",
        Html = "<p>Oi</p>",
        Text = "Oi"
    };

    private static (MailerSendAppService Sut, FakeHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond,
        string apiToken = ApiToken)
    {
        var handler = new FakeHandler(respond);
        var client = new HttpClient(handler) { BaseAddress = new Uri(MailerSendSettings.DEFAULT_API_URL) };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(MailerSendAppService.HTTP_CLIENT_NAME)).Returns(client);
        var settings = Options.Create(new MailerSendSettings
        {
            ApiToken = apiToken,
            FromEmail = "nao-responda@avabot.net",
            FromName = "AvaBot"
        });
        return (new MailerSendAppService(factory.Object, settings, NullLogger<MailerSendAppService>.Instance), handler);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Send_ShouldPostSnakeCaseJson_WithBearerToken_AndReadMessageId()
    {
        var (sut, handler) = Create(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Accepted) { Content = new StringContent("") };
            response.Headers.Add("x-message-id", "msg-123");
            return response;
        });

        var email = Email();
        email.ReplyTo = new MailerSendRecipientInfo { Email = "suporte@avabot.net" };
        var result = await sut.SendAsync(email);

        Assert.Equal("msg-123", result.MessageId);
        Assert.False(result.AllSuppressed);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("https://api.mailersend.com/v1/email", handler.Request.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal(ApiToken, handler.Request.Headers.Authorization.Parameter);

        using var doc = JsonDocument.Parse(handler.Body!);
        var root = doc.RootElement;
        Assert.Equal("nao-responda@avabot.net", root.GetProperty("from").GetProperty("email").GetString());
        Assert.Equal("ana@x.com", root.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("suporte@avabot.net", root.GetProperty("reply_to").GetProperty("email").GetString());
        Assert.Equal("Oi", root.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Send_ShouldOmitNullFields()
    {
        var (sut, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.Accepted));

        await sut.SendAsync(Email());

        using var doc = JsonDocument.Parse(handler.Body!);
        Assert.False(doc.RootElement.TryGetProperty("reply_to", out _));
    }

    [Fact]
    public async Task Send_ShouldFlagAllSuppressed()
    {
        var (sut, _) = Create(_ => Json(HttpStatusCode.Accepted,
            """{"message":"There are some warnings","warnings":[{"type":"ALL_SUPPRESSED","warning":"x","recipients":[{"email":"ana@x.com","reasons":["hard_bounced"]}]}]}"""));

        var result = await sut.SendAsync(Email());

        Assert.True(result.AllSuppressed);
        Assert.Equal(new[] { "ana@x.com" }, result.SuppressedRecipients);
    }

    [Theory]
    [InlineData(401, false)]
    [InlineData(403, false)]
    [InlineData(422, false)]
    [InlineData(500, true)]
    [InlineData(503, true)]
    public async Task Send_ShouldThrowMailerSendException_WithTransientFlag(int status, bool transient)
    {
        var (sut, _) = Create(_ => Json((HttpStatusCode)status,
            """{"message":"The from.email domain must be verified in your account to send emails. #MS42207","errors":{"from.email":["The from.email domain must be verified #MS42207"]}}"""));

        var ex = await Assert.ThrowsAsync<MailerSendException>(() => sut.SendAsync(Email()));

        Assert.Equal((HttpStatusCode)status, ex.StatusCode);
        Assert.Equal(transient, ex.IsTransient);
        Assert.DoesNotContain(ApiToken, ex.Message);
    }

    [Fact]
    public async Task Send_ShouldReadRetryAfter_On429()
    {
        var (sut, _) = Create(_ =>
        {
            var response = Json((HttpStatusCode)429, """{"message":"Too Many Attempts. #MS42903"}""");
            response.Headers.Add("retry-after", "42");
            return response;
        });

        var ex = await Assert.ThrowsAsync<MailerSendException>(() => sut.SendAsync(Email()));

        Assert.True(ex.IsTransient);
        Assert.Equal(42, ex.RetryAfterSeconds);
    }

    [Fact]
    public async Task Send_ShouldTreatTimeoutAsTransient()
    {
        var (sut, _) = Create(_ => throw new TaskCanceledException("timeout"));

        var ex = await Assert.ThrowsAsync<MailerSendException>(() => sut.SendAsync(Email()));

        Assert.Null(ex.StatusCode);
        Assert.True(ex.IsTransient);
    }

    [Fact]
    public async Task Send_ShouldRefuse_WhenTokenIsEmpty()
    {
        var (sut, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.Accepted), apiToken: "");

        var ex = await Assert.ThrowsAsync<MailerSendException>(() => sut.SendAsync(Email()));

        Assert.False(ex.IsTransient);
        Assert.Null(handler.Request);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return _respond(request);
        }
    }
}
