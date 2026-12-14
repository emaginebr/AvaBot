using System.IdentityModel.Tokens.Jwt;
using System.Net.WebSockets;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using AvaBot.API.Auth;
using AvaBot.API.Http;
using AvaBot.Application.Services.Chat;
using AvaBot.Domain.Enums;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Options;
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

                // Feature 029 (research R5) e feature 040 (US1): a sessao informada so abre pelo agente dono, com o
                // JWT da pessoa (painel) ou o codigo de retomada (publica), conferidos antes do upgrade.
                var providedSession = await chatService.GetSessionByIdAsync(providedSessionId);
                var status = AuthorizeSession(
                    providedSession, agent.AgentId, context.Request.Query["resumeToken"].ToString(),
                    providedSession?.PanelUserId != null && IsPanelUserAuthorized(context, providedSession));
                if (status != StatusCodes.Status200OK)
                {
                    context.Response.StatusCode = status;
                    return;
                }
            }

            // Feature 040 (US5): conexoes simultaneas por origem (o painel nao conta), antes do upgrade.
            var origin = ClientOriginReader.From(context);
            var rate = context.RequestServices.GetRequiredService<ChatRateLimiter>();
            var blocks = context.RequestServices.GetRequiredService<ChatBlockService>();
            var limits = context.RequestServices.GetRequiredService<IOptions<ChatLimitsSettings>>().Value;
            var agentLimits = context.RequestServices.GetRequiredService<AgentChatLimits>();
            var isPublic = AiUsageChannelNames.IsPublic(channel);
            using var connectionSlot = isPublic ? rate.TryOpenConnection(agent.AgentId, origin.LimitKey, agentLimits.ValueFor(agent, AgentChatLimits.ConnectionsPerOrigin)) : null;
            if (isPublic && connectionSlot == null)
            {
                await blocks.RecordAsync(agent.AgentId, channel, ChatRefusalReason.Connections);
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                return;
            }

            var ws = await context.WebSockets.AcceptWebSocketAsync();
            var registry = context.RequestServices.GetRequiredService<ChatConnectionRegistry>();
            Guid? connectionId = null;

            // Feature 040 (US3): sessao nova pela propria conexao (caminho legado) respeita o limite por origem.
            async Task<bool> TryStartSessionAsync()
            {
                if (!isPublic || rate.TryStartSession(agent.AgentId, origin.LimitKey, agentLimits.ValueFor(agent, AgentChatLimits.SessionsPerHourPerOrigin)))
                    return true;
                await blocks.RecordAsync(agent.AgentId, channel, ChatRefusalReason.SessionsPerOrigin);
                await SendJsonAsync(ws, new
                {
                    type = "refused",
                    reason = ChatRefusalReason.SessionsPerOrigin.ToKey(),
                    message = ChatRefusedException.MessageFor(ChatRefusalReason.SessionsPerOrigin)
                });
                return false;
            }

            try
            {
                string? resumeToken = null;

                if (sessionId.HasValue)
                {
                    connectionId = await registry.RegisterAsync(sessionId.Value, ws);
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
                        if (!await TryStartSessionAsync())
                            return;
                        var session = await chatService.CreateSessionAsync(agent.AgentId, null, null, null, channel, origin: isPublic ? origin : null);
                        sessionId = session.ChatSessionId;
                        resumeToken = session.ResumeToken;
                        connectionId = await registry.RegisterAsync(sessionId.Value, ws);
                        await SendJsonAsync(ws, new { type = "ready", sessionId = sessionId.Value, resumeToken });
                    }
                }

                // Message loop
                var maxFrameBytes = limits.MaxFrameBytes > 0 ? limits.MaxFrameBytes : int.MaxValue;
                while (ws.State == WebSocketState.Open)
                {
                    var (closed, messageText) = await ReceiveTextAsync(ws, maxFrameBytes);
                    if (closed)
                    {
                        break;
                    }

                    // Feature 040 (FR-016): mensagem grande demais ou invalida nao derruba a conexao.
                    JsonElement message;
                    string? msgType;
                    try
                    {
                        if (messageText == null)
                            throw new JsonException("Mensagem acima do limite");
                        message = JsonSerializer.Deserialize<JsonElement>(messageText);
                        msgType = message.GetProperty("type").GetString();
                    }
                    catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
                    {
                        await SendJsonAsync(ws, new { type = "error", message = InvalidMessage });
                        continue;
                    }

                    if (msgType == "identify")
                    {
                        var name = message.TryGetProperty("name", out var n) ? n.GetString() : null;
                        var email = message.TryGetProperty("email", out var e) ? e.GetString() : null;
                        var phone = message.TryGetProperty("phone", out var p) ? p.GetString() : null;

                        if (!await TryStartSessionAsync())
                            break;
                        var session = await chatService.CreateSessionAsync(agent.AgentId, name, email, phone, channel, origin: isPublic ? origin : null);
                        sessionId = session.ChatSessionId;
                        resumeToken = session.ResumeToken;
                        connectionId = await registry.RegisterAsync(sessionId.Value, ws);
                        await SendJsonAsync(ws, new { type = "ready", sessionId = sessionId.Value, resumeToken });
                    }
                    else if (msgType == "message" && sessionId.HasValue)
                    {
                        var content = message.TryGetProperty("content", out var contentProperty) && contentProperty.ValueKind == JsonValueKind.String
                            ? contentProperty.GetString() ?? ""
                            : "";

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
                        catch (ChatRefusedException refused)
                        {
                            // Feature 040: recusa antes da IA, sem consumir tokens; a conexao continua aberta.
                            await SendJsonAsync(ws, new { type = "refused", reason = refused.Reason.ToKey(), message = refused.UserMessage });
                        }
                        catch (Exception ex) when (AiServiceUnavailable.Is(ex))
                        {
                            // Feature 027: sem saldo ou sem modelos da AvaBot; a conexao continua aberta.
                            await SendJsonAsync(ws, new { type = "error", message = AiServiceUnavailable.Message, code = AiServiceUnavailable.ErrorCode(ex) });
                        }
                        catch (Exception)
                        {
                            // A mensagem interna da excecao nao vai para o visitante.
                            await SendJsonAsync(ws, new { type = "error", message = "Não foi possível responder agora. Tente de novo." });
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
                // So a conexao vigente encerra a sessao: a substituida (outra aba, recarga) nao pode encerrar a nova.
                if (sessionId.HasValue && connectionId.HasValue && registry.Unregister(sessionId.Value, connectionId.Value))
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

    private const string InvalidMessage = "Mensagem inválida.";

    /// <summary>
    /// Feature 040 (FR-016): le uma mensagem inteira (varios frames) ate maxBytes. Acima disso, descarta o resto e
    /// devolve Text nulo; Closed quando o cliente fechou a conexao.
    /// </summary>
    public static async Task<(bool Closed, string? Text)> ReceiveTextAsync(System.Net.WebSockets.WebSocket ws, int maxBytes)
    {
        var buffer = new byte[4096];
        using var received = new MemoryStream();
        var tooBig = false;
        while (true)
        {
            var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
            if (result.MessageType == WebSocketMessageType.Close)
                return (true, null);

            if (!tooBig)
            {
                if (received.Length + result.Count > maxBytes)
                {
                    tooBig = true;
                    received.SetLength(0);
                }
                else
                {
                    received.Write(buffer, 0, result.Count);
                }
            }

            if (result.EndOfMessage)
                break;
        }

        return (false, tooBig ? null : Encoding.UTF8.GetString(received.GetBuffer(), 0, (int)received.Length));
    }

    /// <summary>
    /// Feature 040 (US1): decide se a sessao informada pode ser aberta pelo agente do endereco. Sessao inexistente, de
    /// outro agente ou publica sem o codigo de retomada correto respondem igual (404), para nao confirmar que a sessao
    /// existe; sessao do painel sem o JWT da pessoa responde 401 (feature 029).
    /// </summary>
    public static int AuthorizeSession(ChatSession? session, long agentId, string? resumeToken, bool panelAuthorized)
    {
        if (session == null || session.AgentId != agentId)
            return StatusCodes.Status404NotFound;

        if (session.PanelUserId != null)
            return panelAuthorized ? StatusCodes.Status200OK : StatusCodes.Status401Unauthorized;

        return ResumeTokenMatches(session.ResumeToken, resumeToken) ? StatusCodes.Status200OK : StatusCodes.Status404NotFound;
    }

    private static bool ResumeTokenMatches(string expected, string? provided)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(provided))
            return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(provided));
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
