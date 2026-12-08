using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;

namespace AvaBot.API.Auth;

public static class ClaimsPrincipalExtensions
{
    // Claims emitidas pelo AgentMcpTokenAuthenticationHandler (feature 029): o token representa um agente.
    public const string McpAgentIdClaim = "agent_id";
    public const string McpTokenIdClaim = "mcp_token_id";
    public const string McpTokenNameClaim = "mcp_token_name";

    /// <summary>
    /// Id do usuario autenticado (claim sub do token). Um token antigo, sem sub,
    /// cai no throw e o controller responde 401 (contrato ownership.md).
    /// </summary>
    public static long GetUserId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!long.TryParse(raw, out var userId))
            throw new UnauthorizedAccessException("Token sem identificador de usuario");

        return userId;
    }

    /// <summary>Agente do token MCP que autenticou a requisicao.</summary>
    public static long GetMcpAgentId(this ClaimsPrincipal user)
    {
        if (!long.TryParse(user.FindFirstValue(McpAgentIdClaim), out var agentId))
            throw new UnauthorizedAccessException("Token sem agente");

        return agentId;
    }

    /// <summary>Id do token MCP do agente que autenticou a requisicao.</summary>
    public static long GetMcpTokenId(this ClaimsPrincipal user)
    {
        if (!long.TryParse(user.FindFirstValue(McpTokenIdClaim), out var tokenId))
            throw new UnauthorizedAccessException("Token sem identificador");

        return tokenId;
    }

    /// <summary>Nome do token MCP (vazio quando a requisicao nao veio por token).</summary>
    public static string GetMcpTokenName(this ClaimsPrincipal user)
    {
        return user.FindFirstValue(McpTokenNameClaim) ?? string.Empty;
    }
}
