using System.Security.Claims;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using AvaBot.API.Auth;

namespace AvaBot.API.Mcp;

/// <summary>Identidade do chamador de uma ferramenta (feature 029): o agente do token e o token usado.</summary>
public sealed record McpCaller(long AgentId, long TokenId, string TokenName)
{
    public static McpCaller From(RequestContext<CallToolRequestParams> context)
    {
        return From(context.User);
    }

    public static McpCaller From(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
            throw new McpException(AgentMcpTokenAuthenticationHandler.InvalidTokenMessage);

        try
        {
            return new McpCaller(user.GetMcpAgentId(), user.GetMcpTokenId(), user.GetMcpTokenName());
        }
        catch (UnauthorizedAccessException)
        {
            throw new McpException(AgentMcpTokenAuthenticationHandler.InvalidTokenMessage);
        }
    }
}
