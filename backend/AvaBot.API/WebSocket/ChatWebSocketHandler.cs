using System.IdentityModel.Tokens.Jwt;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using AvaBot.API.Auth;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.API.WebSocket;

public static class ChatWebSocketHandler
{
    /// <summary>Parametro com o JWT do painel (o navegador nao envia header no WebSocket; feature 029).</summary>
    public const string AccessTokenQueryKey = "access_token";
    public static void MapChatWebSocket(this WebApplication app)
    {
        app.Map("/ws/chat/{slug}", async (HttpContext context, string slug) =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = 400;
                return;
            }

            var agentService = context.RequestServices.GetRequiredService<AgentService>();
            var chatService = context.RequestServices.GetRequiredService<ChatService>();
            var freeze = context.RequestServices.GetRequiredService<IAgentFreezeService>();

            var agent = await agentService.GetBySlugAsync(slug);
            if (agent == null || agent.Status == 0)
            {
                context.Response.StatusCode = 404;
                return;
            }

            // O widget envia channel=widget e o chat do painel channel=panel (feature 027); o valor rotula
            // o consumo de tokens (feature 026, R6) e as sessoes criadas aqui.
            var channel = ParseChannel(context.Request.Query["channel"]);

            // Feature 033 (research R4): conta congelada. O chat publico recusa como o agente suspenso; o do painel
            // conecta e responde cada mensagem com o aviso de plano vencido.
            if (channel != AiUsageChannel.Panel && (await freeze.GetAsync(agent)).Frozen)
            {
                context.Response.StatusCode = 404;
                return;
            }

            long? sessionId = null;

            // Check if sessionId was provided via query string (created via REST endpoint)
            if (long.TryParse(context.Request.Query["sessionId"], out var providedSessionId))
            {
                sessionId = providedSessionId;

                // Feature 029 (research R5): sessao do painel so com o JWT da pessoa que a abriu, conferido antes
                // do upgrade; sem isso, quem soubesse o sessionId poderia administrar o agente.
                var providedSession = await chatService.GetSessionByIdAsync(providedSessionId);
                if (providedSession?.PanelUserId != null && !IsPanelUserAuthorized(context, providedSession))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
            }

            var ws = await context.WebSockets.AcceptWebSocketAsync();

            try
            {
                string? resumeToken = null;

            if (sessionId.HasValue)
                {
                    // Session already created via REST, ready to chat
                    // Fetch resume token from session
                    var existingSession = await chatService.GetSessionByIdAsync(sessionId.Value);
                    resumeToken = existingSession?.ResumeToken;
                    await SendJsonAsync(ws, new { type = "ready", sessionId = sessionId.Value, resumeToken });
                }
                else
                {
                    // Legacy flow: collect data via WebSocket
                    var fields = new List<string>();
                    if (agent.CollectName) fields.Add("name");
                    if (agent.CollectEmail) fields.Add("email");
                    if (agent.CollectPhone) fields.Add("phone");

                    if (fields.Count > 0)
                    {
                        await SendJsonAsync(ws, new { type = "collect_data", fields });
                    }
                    else
                    {
                        var session = await chatService.CreateSessionAsync(agent.AgentId, null, null, null, channel);
                        sessionId = session.ChatSessionId;
                        resumeToken = session.ResumeToken;
                        await SendJsonAsync(ws, new { type = "ready", sessionId = sessionId.Value, resumeToken });
                    }
                }

                // Message loop
                var buffer = new byte[4096];
                while (ws.State == WebSocketState.Open)
                {
                    var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }

                    var messageText = Encoding.UTF8.GetString(buffer, 0, result.Count);
                    var message = JsonSerializer.Deserialize<JsonElement>(messageText);
                    var msgType = message.GetProperty("type").GetString();

                    if (msgType == "identify")
                    {
                        var name = message.TryGetProperty("name", out var n) ? n.GetString() : null;
                        var email = message.TryGetProperty("email", out var e) ? e.GetString() : null;
                        var phone = message.TryGetProperty("phone", out var p) ? p.GetString() : null;

                        var session = await chatService.CreateSessionAsync(agent.AgentId, name, email, phone, channel);
                        sessionId = session.ChatSessionId;
                        resumeToken = session.ResumeToken;
                        await SendJsonAsync(ws, new { type = "ready", sessionId = sessionId.Value, resumeToken });
                    }
                    else if (msgType == "message" && sessionId.HasValue)
                    {
                        var content = message.GetProperty("content").GetString() ?? "";

                        // Feature 033: o plano pode vencer (ou ser pago) com a conexao aberta. Congelado, o agente
                        // e relido, para um pagamento confirmado valer sem reconectar.
                        var frozenState = await freeze.GetAsync(agent);
                        if (frozenState.Frozen)
                        {
                            agent = await agentService.GetBySlugAsync(slug) ?? agent;
                            frozenState = await freeze.GetAsync(agent);
                        }
                        if (frozenState.Frozen)
                        {
                            await SendJsonAsync(ws, channel == AiUsageChannel.Panel
                                ? new { type = "error", message = AgentFreezeService.PanelMessage(frozenState), code = AgentFreezeService.FrozenErrorCode }
                                : new { type = "error", message = AgentFreezeService.UnavailableMessage, code = AgentFreezeService.FrozenErrorCode });
                            continue;
                        }

                        try
                        {
                            // Feature 029: andamento das funcoes do agente no chat do painel.
                            await foreach (var token in chatService.ProcessMessageAsync(
                                agent.AgentId, sessionId.Value, agent.SystemPrompt, content, channel,
                                evt => SendJsonAsync(ws, new { type = "function", name = evt.Name, status = evt.Status })))
                            {
                                await SendJsonAsync(ws, new { type = "chunk", content = token });
                            }
                            await SendJsonAsync(ws, new { type = "done" });
                        }
                        catch (Exception ex) when (AiServiceUnavailable.Is(ex))
                        {
                            // Feature 027: sem saldo ou sem modelos da AvaBot; a conexao continua aberta.
                            await SendJsonAsync(ws, new { type = "error", message = AiServiceUnavailable.Message, code = AiServiceUnavailable.ErrorCode(ex) });
                        }
                        catch (Exception ex)
                        {
                            await SendJsonAsync(ws, new { type = "error", message = ex.Message });
                        }
                    }
                }
            }
            catch (WebSocketException)
            {
                // Connection dropped
            }
            finally
            {
                if (sessionId.HasValue)
                {
                    await chatService.EndSessionAsync(sessionId.Value);
                }

                if (ws.State == WebSocketState.Open || ws.State == WebSocketState.CloseReceived)
                {
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                }
            }
        });
    }

    /// <summary>
    /// JWT do painel em access_token, validado com os mesmos parametros do JwtBearer, e sub igual a pessoa da
    /// sessao. O token nunca e logado.
    /// </summary>
    public static bool IsPanelUserAuthorized(HttpContext context, ChatSession session)
    {
        var accessToken = context.Request.Query[AccessTokenQueryKey].ToString();
        if (string.IsNullOrWhiteSpace(accessToken) || session.PanelUserId == null)
            return false;

        var options = context.RequestServices
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        return ValidatePanelToken(accessToken, options.TokenValidationParameters) == session.PanelUserId.Value;
    }

    /// <summary>Id do usuario (sub) de um JWT valido do painel; nulo se invalido, expirado ou sem sub.</summary>
    public static long? ValidatePanelToken(string accessToken, TokenValidationParameters parameters)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = true };
            var principal = handler.ValidateToken(accessToken, parameters, out _);
            return principal.GetUserId();
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static AiUsageChannel ParseChannel(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "widget" => AiUsageChannel.Widget,
        "panel" => AiUsageChannel.Panel,
        _ => AiUsageChannel.Web
    };

    private static async Task SendJsonAsync(System.Net.WebSockets.WebSocket ws, object data)
    {
        var json = JsonSerializer.Serialize(data);
        var bytes = Encoding.UTF8.GetBytes(json);
        await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
    }
}
