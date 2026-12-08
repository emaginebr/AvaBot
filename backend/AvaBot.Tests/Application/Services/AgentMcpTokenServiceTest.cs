using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.Application.Services;

/// <summary>
/// Tokens de acesso MCP do agente (feature 029, T029; substitui McpAccessKeyServiceTest): qualquer membro cria,
/// lista e revoga; valor so na criacao; limite de 10 ativos; plano com MCP para criar, listar e ver o registro.
/// </summary>
public class AgentMcpTokenServiceTest
{
    private const long AgentId = 12;
    private const long OwnerId = 7;
    private const long MemberId = 8;

    private readonly Mock<IAgentMcpTokenRepository<AgentMcpToken>> _repoMock = new();
    private readonly Mock<IAgentFunctionLogRepository<AgentFunctionLog>> _logRepoMock = new();
    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly AgentMcpTokenService _sut;
    private readonly Agent _agent = new() { AgentId = AgentId, OwnerUserId = OwnerId, Name = "Loja", Slug = "loja", Status = 1, PlanKey = PlanKeys.Business };

    public AgentMcpTokenServiceTest()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(_agent);
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(_agent);
        _repoMock.Setup(r => r.InsertAsync(It.IsAny<AgentMcpToken>()))
            .ReturnsAsync((AgentMcpToken t) => { t.AgentMcpTokenId = 30; return t; });
        _repoMock.Setup(r => r.UpdateAsync(It.IsAny<AgentMcpToken>())).ReturnsAsync((AgentMcpToken t) => t);

        _sut = new AgentMcpTokenService(_repoMock.Object, _logRepoMock.Object, ControllerTestHelpers.AgentService(_agentsMock.Object),
            ControllerTestHelpers.PlanPolicy(), NullLogger<AgentMcpTokenService>.Instance);
    }

    private static AgentMcpToken Stored(string plain, int status = AgentMcpToken.StatusActive, DateTime? lastUsedAt = null, long agentId = AgentId) => new()
    {
        AgentMcpTokenId = 30,
        AgentId = agentId,
        Name = "Claude",
        TokenHash = AgentMcpToken.ComputeHash(plain),
        TokenPrefix = AgentMcpToken.ExtractPrefix(plain),
        Status = status,
        LastUsedAt = lastUsedAt,
        Agent = new Agent { AgentId = agentId, OwnerUserId = OwnerId }
    };

    // ---------- CreateAsync ----------

    [Fact]
    public async Task CreateAsync_ShouldReturnThePlainTokenOnce_AndStoreOnlyHashAndPrefix()
    {
        _repoMock.Setup(r => r.CountActiveAsync(AgentId)).ReturnsAsync(0);
        AgentMcpToken? stored = null;
        _repoMock.Setup(r => r.InsertAsync(It.IsAny<AgentMcpToken>()))
            .Callback<AgentMcpToken>(t => stored = t)
            .ReturnsAsync((AgentMcpToken t) => { t.AgentMcpTokenId = 30; return t; });

        var (token, plain) = await _sut.CreateAsync(AgentId, MemberId, "  Claude do Rodrigo ");

        Assert.True(AgentMcpToken.HasExpectedFormat(plain));
        Assert.NotNull(stored);
        Assert.Equal(AgentId, stored!.AgentId);
        Assert.Equal("Claude do Rodrigo", stored.Name);
        Assert.Equal(MemberId, stored.CreatedByUserId);
        Assert.Equal(AgentMcpToken.ComputeHash(plain), stored.TokenHash);
        Assert.Equal(plain.Substring(AgentMcpToken.Prefix.Length, 8), stored.TokenPrefix);
        Assert.True(stored.IsActive);
        Assert.Null(stored.LastUsedAt);
        Assert.Null(stored.RevokedAt);
        Assert.DoesNotContain(plain, stored.TokenHash);
        Assert.Same(stored, token);
    }

    [Fact]
    public async Task CreateAsync_ShouldReturnTheReloadedToken_WithTheCreator()
    {
        var reloaded = new AgentMcpToken { AgentMcpTokenId = 30, AgentId = AgentId, Name = "Claude", CreatedBy = new User { Name = "Ana" } };
        _repoMock.Setup(r => r.GetByIdAsync(AgentId, 30)).ReturnsAsync(reloaded);

        var (token, _) = await _sut.CreateAsync(AgentId, OwnerId, "Claude");

        Assert.Same(reloaded, token);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_ShouldRefuseAnEmptyName(string? name)
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateAsync(AgentId, OwnerId, name));

        Assert.Equal(AgentMcpTokenService.InvalidNameMessage, ex.Message);
        Assert.Equal("Informe um nome de até 100 caracteres.", ex.Message);
        _repoMock.Verify(r => r.InsertAsync(It.IsAny<AgentMcpToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ShouldRefuseANameLongerThan100()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateAsync(AgentId, OwnerId, new string('a', 101)));

        var (token, _) = await _sut.CreateAsync(AgentId, OwnerId, new string('a', 100));
        Assert.Equal(100, token.Name.Length);
    }

    [Fact]
    public async Task CreateAsync_ShouldRefuse_WhenTheAgentAlreadyHasTenActiveTokens()
    {
        _repoMock.Setup(r => r.CountActiveAsync(AgentId)).ReturnsAsync(10);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.CreateAsync(AgentId, OwnerId, "Mais um"));

        Assert.Equal("Limite de 10 tokens ativos por agente.", ex.Message);
        _repoMock.Verify(r => r.InsertAsync(It.IsAny<AgentMcpToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ShouldAllowTheTenthToken()
    {
        _repoMock.Setup(r => r.CountActiveAsync(AgentId)).ReturnsAsync(9);

        await _sut.CreateAsync(AgentId, OwnerId, "Decimo");

        _repoMock.Verify(r => r.InsertAsync(It.IsAny<AgentMcpToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ShouldAnswerNotFound_ForANonMember()
    {
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.CreateAsync(AgentId, 555, "Claude"));

        Assert.Equal(AgentMcpTokenService.AgentNotFoundMessage, ex.Message);
        _repoMock.Verify(r => r.InsertAsync(It.IsAny<AgentMcpToken>()), Times.Never);
    }

    [Theory]
    [InlineData(PlanKeys.Free)]
    [InlineData(PlanKeys.Basic)]
    [InlineData(PlanKeys.Pro)]
    public async Task CreateAsync_ShouldRefuseWithThePlanError_WhenThePlanHasNoMcp(string planKey)
    {
        _agent.PlanKey = planKey;

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.CreateAsync(AgentId, OwnerId, "Claude"));

        Assert.Equal(PlanFeature.Mcp, ex.Feature);
        _repoMock.Verify(r => r.InsertAsync(It.IsAny<AgentMcpToken>()), Times.Never);
    }

    // ---------- ListAsync ----------

    [Fact]
    public async Task ListAsync_ShouldReturnTheTokensWithTheActiveCount_WithoutPlainValues()
    {
        var tokens = new List<AgentMcpToken> { Stored(AgentMcpToken.GenerateToken()), Stored(AgentMcpToken.GenerateToken(), AgentMcpToken.StatusRevoked) };
        _repoMock.Setup(r => r.ListByAgentAsync(AgentId, AgentMcpTokenService.ListLimit)).ReturnsAsync(tokens);
        _repoMock.Setup(r => r.CountActiveAsync(AgentId)).ReturnsAsync(1);

        var (list, active) = await _sut.ListAsync(AgentId, MemberId);

        Assert.Same(tokens, list);
        Assert.Equal(1, active);
        Assert.Equal(50, AgentMcpTokenService.ListLimit);
    }

    [Fact]
    public async Task ListAsync_ShouldRefuse_WhenThePlanHasNoMcp()
    {
        _agent.PlanKey = PlanKeys.Pro;

        await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.ListAsync(AgentId, OwnerId));
        _repoMock.Verify(r => r.ListByAgentAsync(It.IsAny<long>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ListAsync_ShouldAnswerNotFound_ForANonMember()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.ListAsync(AgentId, 555));
    }

    // ---------- RevokeAsync ----------

    [Fact]
    public async Task RevokeAsync_ShouldMarkAsRevoked_WithTheDate()
    {
        var token = Stored(AgentMcpToken.GenerateToken());
        _repoMock.Setup(r => r.GetByIdAsync(AgentId, 30)).ReturnsAsync(token);

        var revoked = await _sut.RevokeAsync(AgentId, MemberId, 30);

        Assert.False(revoked.IsActive);
        Assert.Equal(AgentMcpToken.StatusRevoked, revoked.Status);
        Assert.NotNull(revoked.RevokedAt);
        _repoMock.Verify(r => r.UpdateAsync(token), Times.Once);
    }

    [Fact]
    public async Task RevokeAsync_ShouldBeIdempotent_ForAnAlreadyRevokedToken()
    {
        var revokedAt = DateTime.UtcNow.AddDays(-1);
        var token = Stored(AgentMcpToken.GenerateToken(), AgentMcpToken.StatusRevoked);
        token.RevokedAt = revokedAt;
        _repoMock.Setup(r => r.GetByIdAsync(AgentId, 30)).ReturnsAsync(token);

        var result = await _sut.RevokeAsync(AgentId, OwnerId, 30);

        Assert.Equal(revokedAt, result.RevokedAt);
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<AgentMcpToken>()), Times.Never);
    }

    [Fact]
    public async Task RevokeAsync_ShouldAnswerTokenNotFound_ForATokenOfAnotherAgent()
    {
        // O repositorio busca por (agente, token): o token do agente 99 nao aparece para o agente 12.
        _repoMock.Setup(r => r.GetByIdAsync(99, 31)).ReturnsAsync(Stored(AgentMcpToken.GenerateToken(), agentId: 99));

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.RevokeAsync(AgentId, OwnerId, 31));

        Assert.Equal("Token não encontrado.", ex.Message);
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<AgentMcpToken>()), Times.Never);
    }

    [Fact]
    public async Task RevokeAsync_ShouldWork_EvenAfterThePlanLostMcp()
    {
        _agent.PlanKey = PlanKeys.Basic;
        _repoMock.Setup(r => r.GetByIdAsync(AgentId, 30)).ReturnsAsync(Stored(AgentMcpToken.GenerateToken()));

        var revoked = await _sut.RevokeAsync(AgentId, OwnerId, 30);

        Assert.False(revoked.IsActive);
    }

    [Fact]
    public async Task RevokeAsync_ShouldAnswerAgentNotFound_ForANonMember()
    {
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.RevokeAsync(AgentId, 555, 30));

        Assert.Equal(AgentMcpTokenService.AgentNotFoundMessage, ex.Message);
    }

    // ---------- GetLogsAsync ----------

    [Fact]
    public async Task GetLogsAsync_ShouldClampThePage_AndLimitToNinetyDays()
    {
        DateTime since = default;
        _logRepoMock.Setup(r => r.ListPageAsync(AgentId, 1, AgentMcpTokenService.MaxLogPageSize, It.IsAny<DateTime>()))
            .Callback<long, int, int, DateTime>((_, _, _, s) => since = s)
            .ReturnsAsync((new List<AgentFunctionLog>(), 0));

        var (_, total, page, pageSize) = await _sut.GetLogsAsync(AgentId, MemberId, 0, 1000);

        Assert.Equal(0, total);
        Assert.Equal(1, page);
        Assert.Equal(100, pageSize);
        Assert.InRange(since, DateTime.UtcNow.AddDays(-90).AddMinutes(-1), DateTime.UtcNow.AddDays(-90).AddMinutes(1));
    }

    [Fact]
    public async Task GetLogsAsync_ShouldUseTheDefaultPageSize_WhenItIsInvalid()
    {
        _logRepoMock.Setup(r => r.ListPageAsync(AgentId, 2, AgentMcpTokenService.DefaultLogPageSize, It.IsAny<DateTime>()))
            .ReturnsAsync((new List<AgentFunctionLog>(), 0));

        var (_, _, page, pageSize) = await _sut.GetLogsAsync(AgentId, OwnerId, 2, 0);

        Assert.Equal(2, page);
        Assert.Equal(20, pageSize);
    }

    [Fact]
    public async Task GetLogsAsync_ShouldRefuse_WhenThePlanHasNoMcp()
    {
        _agent.PlanKey = PlanKeys.Free;

        await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => _sut.GetLogsAsync(AgentId, OwnerId, 1, 20));
    }

    // ---------- AuthenticateAsync ----------

    [Fact]
    public async Task AuthenticateAsync_ShouldReturnValid_ForAnActiveToken()
    {
        var plain = AgentMcpToken.GenerateToken();
        var stored = Stored(plain);
        _repoMock.Setup(r => r.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plain))).ReturnsAsync(stored);

        var result = await _sut.AuthenticateAsync(plain);

        Assert.Equal(AgentMcpTokenAuthStatus.Valid, result.Status);
        Assert.Same(stored, result.Token);
    }

    [Fact]
    public async Task AuthenticateAsync_ShouldBeInvalid_ForARevokedOrUnknownToken()
    {
        // GetActiveByHashAsync so devolve ativos: revogado = nao encontrado.
        var result = await _sut.AuthenticateAsync(AgentMcpToken.GenerateToken());

        Assert.Equal(AgentMcpTokenAuthStatus.Invalid, result.Status);
        Assert.Null(result.Token);
    }

    [Fact]
    public async Task AuthenticateAsync_ShouldBeInvalid_WhenTheAgentIsNotLoaded()
    {
        var plain = AgentMcpToken.GenerateToken();
        var stored = Stored(plain);
        stored.Agent = null;
        _repoMock.Setup(r => r.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plain))).ReturnsAsync(stored);

        Assert.Equal(AgentMcpTokenAuthStatus.Invalid, (await _sut.AuthenticateAsync(plain)).Status);
    }

    [Fact]
    public async Task AuthenticateAsync_ShouldRecognizeTheLegacyKey_WithoutQueryingTheDatabase()
    {
        var result = await _sut.AuthenticateAsync("avabot_mcp_AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_abcd");

        Assert.Equal(AgentMcpTokenAuthStatus.LegacyKey, result.Status);
        _repoMock.Verify(r => r.GetActiveByHashAsync(It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiI3In0.x")]
    [InlineData("avabot_agt_curto")]
    public async Task AuthenticateAsync_ShouldBeInvalid_WithoutQueryingTheDatabase_ForAnotherFormat(string? value)
    {
        var result = await _sut.AuthenticateAsync(value);

        Assert.Equal(AgentMcpTokenAuthStatus.Invalid, result.Status);
        _repoMock.Verify(r => r.GetActiveByHashAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AuthenticateAsync_ShouldNotDependOnThePlan()
    {
        // A listagem de ferramentas continua respondendo; quem recusa sao as funcoes (contracts/api.md).
        var plain = AgentMcpToken.GenerateToken();
        var stored = Stored(plain);
        stored.Agent!.PlanKey = PlanKeys.Free;
        _repoMock.Setup(r => r.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plain))).ReturnsAsync(stored);

        Assert.Equal(AgentMcpTokenAuthStatus.Valid, (await _sut.AuthenticateAsync(plain)).Status);
    }

    [Fact]
    public async Task AuthenticateAsync_ShouldTouchLastUsed_WhenItWasNeverUsed()
    {
        var plain = AgentMcpToken.GenerateToken();
        _repoMock.Setup(r => r.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plain))).ReturnsAsync(Stored(plain));

        await _sut.AuthenticateAsync(plain);

        _repoMock.Verify(r => r.TouchLastUsedAsync(30, It.IsAny<DateTime>(), TimeSpan.FromMinutes(1)), Times.Once);
    }

    [Fact]
    public async Task AuthenticateAsync_ShouldNotTouchLastUsed_WithinOneMinute()
    {
        var plain = AgentMcpToken.GenerateToken();
        _repoMock.Setup(r => r.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plain))).ReturnsAsync(Stored(plain, lastUsedAt: DateTime.UtcNow.AddSeconds(-20)));

        await _sut.AuthenticateAsync(plain);

        _repoMock.Verify(r => r.TouchLastUsedAsync(It.IsAny<long>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task AuthenticateAsync_ShouldStillAuthenticate_WhenTouchingLastUsedFails()
    {
        var plain = AgentMcpToken.GenerateToken();
        _repoMock.Setup(r => r.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plain))).ReturnsAsync(Stored(plain, lastUsedAt: DateTime.UtcNow.AddHours(-1)));
        _repoMock.Setup(r => r.TouchLastUsedAsync(It.IsAny<long>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>())).ThrowsAsync(new Exception("banco"));

        Assert.Equal(AgentMcpTokenAuthStatus.Valid, (await _sut.AuthenticateAsync(plain)).Status);
    }
}
