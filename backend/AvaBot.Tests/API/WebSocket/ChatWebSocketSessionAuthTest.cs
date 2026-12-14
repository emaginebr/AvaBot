using Microsoft.AspNetCore.Http;
using Xunit;
using AvaBot.API.WebSocket;
using AvaBot.Domain.Models;

namespace AvaBot.Tests.API.WebSocket;

/// <summary>
/// Feature 040 (US1): a sessão informada na conexão só abre pelo agente dono, com o código de retomada (pública) ou o
/// JWT da pessoa (painel). Sessão inexistente, de outro agente ou com código errado respondem igual (404).
/// </summary>
public class ChatWebSocketSessionAuthTest
{
    private const long AgentId = 12;
    private const string Token = "d5c0e3a2-6b0e-4c53-9a5d-0c7f7f6a1b11";

    private static ChatSession Public(long agentId = AgentId) =>
        new() { ChatSessionId = 40, AgentId = agentId, ResumeToken = Token };

    private static ChatSession Panel(long agentId = AgentId) =>
        new() { ChatSessionId = 41, AgentId = agentId, ResumeToken = Token, PanelUserId = 7 };

    [Fact]
    public void AuthorizeSession_ShouldAccept_APublicSessionOfTheAgentWithTheRightToken() =>
        Assert.Equal(StatusCodes.Status200OK, ChatWebSocketHandler.AuthorizeSession(Public(), AgentId, Token, false));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("outro-token")]
    [InlineData("D5C0E3A2-6B0E-4C53-9A5D-0C7F7F6A1B11")]
    public void AuthorizeSession_ShouldRefuseWith404_APublicSessionWithoutTheRightToken(string? token) =>
        Assert.Equal(StatusCodes.Status404NotFound, ChatWebSocketHandler.AuthorizeSession(Public(), AgentId, token, false));

    [Fact]
    public void AuthorizeSession_ShouldRefuseWith404_ASessionOfAnotherAgent_EvenWithTheRightToken() =>
        Assert.Equal(StatusCodes.Status404NotFound, ChatWebSocketHandler.AuthorizeSession(Public(agentId: 99), AgentId, Token, false));

    [Fact]
    public void AuthorizeSession_ShouldRefuseWith404_AMissingSession() =>
        Assert.Equal(StatusCodes.Status404NotFound, ChatWebSocketHandler.AuthorizeSession(null, AgentId, Token, false));

    [Fact]
    public void AuthorizeSession_ShouldAccept_APanelSessionWithTheOwnersJwt() =>
        Assert.Equal(StatusCodes.Status200OK, ChatWebSocketHandler.AuthorizeSession(Panel(), AgentId, null, true));

    [Fact]
    public void AuthorizeSession_ShouldRefuseWith401_APanelSessionWithoutTheJwt_EvenWithTheResumeToken() =>
        Assert.Equal(StatusCodes.Status401Unauthorized, ChatWebSocketHandler.AuthorizeSession(Panel(), AgentId, Token, false));

    [Fact]
    public void AuthorizeSession_ShouldRefuseWith404_APanelSessionOfAnotherAgent_EvenWithTheJwt() =>
        Assert.Equal(StatusCodes.Status404NotFound, ChatWebSocketHandler.AuthorizeSession(Panel(agentId: 99), AgentId, null, true));
}
