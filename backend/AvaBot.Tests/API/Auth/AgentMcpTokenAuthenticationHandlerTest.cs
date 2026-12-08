using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.API.Auth;
using AvaBot.API.Mcp;
using AvaBot.Application.Services;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.API.Auth;

/// <summary>
/// Esquema AgentMcpToken do /mcp (feature 029, T032): o token identifica o agente; chave por conta antiga
/// recebe a mensagem de FR-012; revogado ou desconhecido, "Token invalido ou revogado".
/// </summary>
public class AgentMcpTokenAuthenticationHandlerTest
{
    private readonly Mock<IAgentMcpTokenRepository<AgentMcpToken>> _repoMock = new();
    private readonly AgentMcpTokenService _service;

    public AgentMcpTokenAuthenticationHandlerTest()
    {
        _service = new AgentMcpTokenService(_repoMock.Object, new Mock<IAgentFunctionLogRepository<AgentFunctionLog>>().Object,
            ControllerTestHelpers.AgentService(new Mock<IAgentRepository<Agent>>().Object), ControllerTestHelpers.PlanPolicy(),
            NullLogger<AgentMcpTokenService>.Instance);
    }

    private async Task<(AgentMcpTokenAuthenticationHandler Handler, HttpContext Context)> CreateAsync(string? authorization)
    {
        var options = new Mock<IOptionsMonitor<AuthenticationSchemeOptions>>();
        options.Setup(o => o.Get(It.IsAny<string>())).Returns(new AuthenticationSchemeOptions());

        var handler = new AgentMcpTokenAuthenticationHandler(options.Object, NullLoggerFactory.Instance, UrlEncoder.Default, _service);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        if (authorization != null)
            context.Request.Headers.Authorization = authorization;

        await handler.InitializeAsync(
            new AuthenticationScheme(AgentMcpTokenAuthenticationHandler.SchemeName, null, typeof(AgentMcpTokenAuthenticationHandler)),
            context);
        return (handler, context);
    }

    private static async Task<(int Status, string Message, string WwwAuthenticate)> ChallengeAsync(AgentMcpTokenAuthenticationHandler handler, HttpContext context)
    {
        await handler.ChallengeAsync(new AuthenticationProperties());
        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.False(doc.RootElement.GetProperty("sucesso").GetBoolean());
        return (context.Response.StatusCode, doc.RootElement.GetProperty("mensagem").GetString()!, context.Response.Headers.WWWAuthenticate.ToString());
    }

    private string ArrangeActiveToken(long agentId = 12, long tokenId = 30, string name = "Claude do Rodrigo")
    {
        var plain = AgentMcpToken.GenerateToken();
        _repoMock.Setup(r => r.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plain))).ReturnsAsync(new AgentMcpToken
        {
            AgentMcpTokenId = tokenId,
            AgentId = agentId,
            Name = name,
            Status = AgentMcpToken.StatusActive,
            LastUsedAt = DateTime.UtcNow,
            Agent = new Agent { AgentId = agentId, OwnerUserId = 7 }
        });
        return plain;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic dXNlcjpwYXNz")]
    public async Task ShouldReturnNoResult_WithoutABearerHeader(string? authorization)
    {
        var (handler, _) = await CreateAsync(authorization);

        var result = await handler.AuthenticateAsync();

        Assert.True(result.None);
        _repoMock.Verify(r => r.GetActiveByHashAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Challenge_WithoutHeader_ShouldAnswer401_WithTheInvalidTokenMessage()
    {
        var (handler, context) = await CreateAsync(null);
        await handler.AuthenticateAsync();

        var (status, message, www) = await ChallengeAsync(handler, context);

        Assert.Equal(StatusCodes.Status401Unauthorized, status);
        Assert.Equal("Token inválido ou revogado.", message);
        Assert.Equal("Bearer", www);
    }

    [Fact]
    public async Task LegacyAccountKey_ShouldFail_WithTheFr012Message()
    {
        var (handler, context) = await CreateAsync("Bearer avabot_mcp_AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_abcd");

        var result = await handler.AuthenticateAsync();
        var (status, message, _) = await ChallengeAsync(handler, context);

        Assert.False(result.Succeeded);
        Assert.Equal(AgentMcpTokenAuthenticationHandler.LegacyKeyMessage, result.Failure!.Message);
        Assert.Equal(StatusCodes.Status401Unauthorized, status);
        Assert.Equal("Esta chave não vale mais: o MCP agora é por agente. Crie um token na área MCP do agente.", message);
    }

    [Fact]
    public async Task RevokedOrUnknownToken_ShouldFail_WithTheInvalidTokenMessage()
    {
        var (handler, context) = await CreateAsync($"Bearer {AgentMcpToken.GenerateToken()}");

        var result = await handler.AuthenticateAsync();
        var (status, message, _) = await ChallengeAsync(handler, context);

        Assert.False(result.Succeeded);
        Assert.Equal(StatusCodes.Status401Unauthorized, status);
        Assert.Equal(AgentMcpTokenAuthenticationHandler.InvalidTokenMessage, message);
    }

    [Fact]
    public async Task PanelJwt_ShouldNotBeAcceptedOnMcp()
    {
        var (handler, _) = await CreateAsync("Bearer eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiI3In0.assinatura");

        var result = await handler.AuthenticateAsync();

        Assert.False(result.Succeeded);
        Assert.Equal(AgentMcpTokenAuthenticationHandler.InvalidTokenMessage, result.Failure!.Message);
    }

    [Fact]
    public async Task ValidToken_ShouldProduceTheAgentAndTokenClaims_WithoutAUser()
    {
        var plain = ArrangeActiveToken();
        var (handler, _) = await CreateAsync($"bearer   {plain}  ");

        var result = await handler.AuthenticateAsync();

        Assert.True(result.Succeeded);
        var user = result.Principal!;
        Assert.Equal(AgentMcpTokenAuthenticationHandler.SchemeName, result.Ticket!.AuthenticationScheme);
        Assert.True(user.Identity!.IsAuthenticated);
        Assert.Equal(12, user.GetMcpAgentId());
        Assert.Equal(30, user.GetMcpTokenId());
        Assert.Equal("Claude do Rodrigo", user.GetMcpTokenName());
        Assert.Equal("Claude do Rodrigo", user.Identity.Name);
        // O token nao representa uma pessoa: sem sub/NameIdentifier.
        Assert.Null(user.FindFirst(ClaimTypes.NameIdentifier));
        Assert.Throws<UnauthorizedAccessException>(() => user.GetUserId());
        // O valor do token nunca vira claim.
        Assert.DoesNotContain(user.Claims, c => c.Value.Contains(plain));
    }

    [Fact]
    public async Task ValidToken_ClaimsShouldBuildTheMcpCaller()
    {
        var plain = ArrangeActiveToken(agentId: 44, tokenId: 9, name: "Cursor");
        var (handler, _) = await CreateAsync($"Bearer {plain}");

        var caller = McpCaller.From((await handler.AuthenticateAsync()).Principal);

        Assert.Equal(new McpCaller(44, 9, "Cursor"), caller);
    }
}
