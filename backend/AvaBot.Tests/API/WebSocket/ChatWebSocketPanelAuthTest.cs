using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using AvaBot.API.Auth;
using AvaBot.API.WebSocket;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Tests.API.WebSocket;

/// <summary>
/// WebSocket do chat do painel (feature 029, research R5, T040): sessao com panel_user_id so conecta com o JWT
/// (access_token) da mesma pessoa, validado com os parametros do JwtBearer. Sessao publica nao exige.
/// </summary>
public class ChatWebSocketPanelAuthTest
{
    private const string Secret = "segredo-de-teste-com-mais-de-32-caracteres!!";
    private const long PanelUserId = 7;

    private static TokenValidationParameters Parameters(string secret = Secret) => new()
    {
        ValidateIssuer = false,
        ValidateAudience = false,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret))
    };

    private static JwtTokenIssuer Issuer(string secret = Secret, int? minutes = null)
    {
        var settings = new Dictionary<string, string?> { ["Auth:JwtSecret"] = secret };
        if (minutes.HasValue) settings["Auth:TokenExpirationMinutes"] = minutes.Value.ToString();
        return new JwtTokenIssuer(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }

    private static string PanelToken(long userId = PanelUserId, string secret = Secret) =>
        Issuer(secret).Issue(new User { UserId = userId, Name = "Ana", Email = "ana@exemplo.com" }).Token;

    private static HttpContext Context(string? accessToken)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.TokenValidationParameters = Parameters();
                o.MapInboundClaims = true;
            });

        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Request.QueryString = accessToken == null
            ? new QueryString("?sessionId=40&channel=panel")
            : QueryString.Create(new Dictionary<string, string?> { ["sessionId"] = "40", ["channel"] = "panel", [ChatWebSocketHandler.AccessTokenQueryKey] = accessToken });
        return context;
    }

    private static ChatSession PanelSession(long? panelUserId = PanelUserId) => new()
    {
        ChatSessionId = 40,
        AgentId = 12,
        Channel = AiUsageChannel.Panel,
        PanelUserId = panelUserId
    };

    // ---------- ValidatePanelToken ----------

    [Fact]
    public void ValidatePanelToken_ShouldReturnTheSub_OfAValidPanelJwt()
    {
        Assert.Equal(PanelUserId, ChatWebSocketHandler.ValidatePanelToken(PanelToken(), Parameters()));
    }

    [Fact]
    public void ValidatePanelToken_ShouldRejectATokenSignedWithAnotherKey()
    {
        var token = PanelToken(secret: "outro-segredo-com-mais-de-32-caracteres!!!!");

        Assert.Null(ChatWebSocketHandler.ValidatePanelToken(token, Parameters()));
    }

    [Fact]
    public void ValidatePanelToken_ShouldRejectAnExpiredToken()
    {
        var expired = new JwtSecurityToken(
            claims: [new Claim(JwtRegisteredClaimNames.Sub, PanelUserId.ToString())],
            notBefore: DateTime.UtcNow.AddHours(-2),
            expires: DateTime.UtcNow.AddHours(-1),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret)), SecurityAlgorithms.HmacSha256));
        var token = new JwtSecurityTokenHandler().WriteToken(expired);

        Assert.Null(ChatWebSocketHandler.ValidatePanelToken(token, Parameters()));
    }

    [Fact]
    public void ValidatePanelToken_ShouldRejectATokenWithoutSub()
    {
        var noSub = new JwtSecurityToken(
            claims: [new Claim(JwtRegisteredClaimNames.Email, "ana@exemplo.com")],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret)), SecurityAlgorithms.HmacSha256));

        Assert.Null(ChatWebSocketHandler.ValidatePanelToken(new JwtSecurityTokenHandler().WriteToken(noSub), Parameters()));
    }

    [Theory]
    [InlineData("lixo")]
    [InlineData("a.b.c")]
    [InlineData("avabot_agt_AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_abcdefg")]
    public void ValidatePanelToken_ShouldRejectMalformedValues(string value)
    {
        Assert.Null(ChatWebSocketHandler.ValidatePanelToken(value, Parameters()));
    }

    // ---------- IsPanelUserAuthorized ----------

    [Fact]
    public void IsPanelUserAuthorized_ShouldAccept_TheJwtOfThePersonWhoOpenedTheSession()
    {
        Assert.True(ChatWebSocketHandler.IsPanelUserAuthorized(Context(PanelToken()), PanelSession()));
    }

    [Fact]
    public void IsPanelUserAuthorized_ShouldRefuse_WithoutAccessToken()
    {
        Assert.False(ChatWebSocketHandler.IsPanelUserAuthorized(Context(null), PanelSession()));
        Assert.False(ChatWebSocketHandler.IsPanelUserAuthorized(Context("  "), PanelSession()));
    }

    [Fact]
    public void IsPanelUserAuthorized_ShouldRefuse_AnInvalidToken()
    {
        Assert.False(ChatWebSocketHandler.IsPanelUserAuthorized(Context("token-invalido"), PanelSession()));
    }

    [Fact]
    public void IsPanelUserAuthorized_ShouldRefuse_TheValidJwtOfAnotherUser()
    {
        Assert.False(ChatWebSocketHandler.IsPanelUserAuthorized(Context(PanelToken(userId: 8)), PanelSession()));
    }

    [Fact]
    public void IsPanelUserAuthorized_ShouldRefuse_ATokenSignedWithAnotherKey()
    {
        var forged = PanelToken(secret: "chave-forjada-com-mais-de-32-caracteres!!!!!");

        Assert.False(ChatWebSocketHandler.IsPanelUserAuthorized(Context(forged), PanelSession()));
    }

    [Fact]
    public void IsPanelUserAuthorized_ShouldRefuse_ASessionWithoutPanelUser()
    {
        // O handler so chama a validacao para sessoes do painel; sem panel_user_id nao ha a quem conferir.
        Assert.False(ChatWebSocketHandler.IsPanelUserAuthorized(Context(PanelToken()), PanelSession(panelUserId: null)));
    }

    [Fact]
    public void AccessTokenQueryKey_ShouldBeAccessToken()
    {
        Assert.Equal("access_token", ChatWebSocketHandler.AccessTokenQueryKey);
    }
}
