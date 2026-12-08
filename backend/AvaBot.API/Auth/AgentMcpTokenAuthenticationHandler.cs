using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services;

namespace AvaBot.API.Auth;

/// <summary>
/// Esquema "AgentMcpToken" (feature 029): autentica o endpoint /mcp pelo token do agente
/// (Authorization: Bearer avabot_agt_...). A identidade e o agente do token, nao uma pessoa. Chave antiga por
/// conta (avabot_mcp_) recebe a mensagem de FR-012; qualquer outra falha, "Token invalido ou revogado".
/// O valor recebido nunca e logado.
/// </summary>
public class AgentMcpTokenAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "AgentMcpToken";
    public const string PolicyName = "AgentMcpTokenPolicy";
    public const string InvalidTokenMessage = AgentMcpTokenService.InvalidTokenMessage;
    public const string LegacyKeyMessage = AgentMcpTokenService.LegacyKeyMessage;

    private const string FailureItemKey = "AgentMcpToken.Failure";

    private readonly AgentMcpTokenService _tokenService;

    public AgentMcpTokenAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        AgentMcpTokenService tokenService)
        : base(options, logger, encoder)
    {
        _tokenService = tokenService;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var plainToken = header["Bearer ".Length..].Trim();
        var result = await _tokenService.AuthenticateAsync(plainToken);

        if (result.Status == AgentMcpTokenAuthStatus.LegacyKey)
            return Fail(LegacyKeyMessage);

        var token = result.Token;
        if (result.Status != AgentMcpTokenAuthStatus.Valid || token?.Agent == null)
            return Fail(InvalidTokenMessage);

        var claims = new List<Claim>
        {
            new(ClaimsPrincipalExtensions.McpAgentIdClaim, token.AgentId.ToString()),
            new(ClaimsPrincipalExtensions.McpTokenIdClaim, token.AgentMcpTokenId.ToString()),
            new(ClaimsPrincipalExtensions.McpTokenNameClaim, token.Name),
            new(ClaimTypes.Name, token.Name)
        };

        var identity = new ClaimsIdentity(claims, SchemeName, ClaimTypes.Name, ClaimTypes.Role);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return AuthenticateResult.Success(ticket);
    }

    private AuthenticateResult Fail(string message)
    {
        Context.Items[FailureItemKey] = message;
        return AuthenticateResult.Fail(message);
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var message = Context.Items.TryGetValue(FailureItemKey, out var value) && value is string text
            ? text
            : InvalidTokenMessage;

        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer";
        Response.ContentType = "application/json";
        var body = JsonSerializer.Serialize(new { sucesso = false, mensagem = message });
        await Response.WriteAsync(body);
    }
}
