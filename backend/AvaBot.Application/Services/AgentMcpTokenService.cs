using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services;

/// <summary>Resultado da autenticacao de um valor recebido no /mcp.</summary>
public enum AgentMcpTokenAuthStatus
{
    Valid = 1,
    /// <summary>Chave por conta (avabot_mcp_), que deixou de valer (FR-012).</summary>
    LegacyKey = 2,
    Invalid = 3
}

public sealed record AgentMcpTokenAuthResult(AgentMcpTokenAuthStatus Status, AgentMcpToken? Token = null)
{
    public static readonly AgentMcpTokenAuthResult Legacy = new(AgentMcpTokenAuthStatus.LegacyKey);
    public static readonly AgentMcpTokenAuthResult Invalid = new(AgentMcpTokenAuthStatus.Invalid);
}

/// <summary>
/// Tokens de acesso MCP do agente (feature 029). O valor em claro e devolvido uma unica vez por CreateAsync
/// e nunca e logado; o banco guarda so o hash e um prefixo de exibicao. Qualquer membro cria, lista e revoga.
/// </summary>
public class AgentMcpTokenService
{
    public const int MaxActiveTokens = 10;
    public const int ListLimit = 50;
    public const int MaxNameLength = 100;
    public const int LogRetentionDays = 90;
    public const int DefaultLogPageSize = 20;
    public const int MaxLogPageSize = 100;

    public const string InvalidNameMessage = "Informe um nome de até 100 caracteres.";
    public const string LimitMessage = "Limite de 10 tokens ativos por agente.";
    public const string NotFoundMessage = "Token não encontrado.";
    public const string AgentNotFoundMessage = "Agente nao encontrado";
    public const string InvalidTokenMessage = "Token inválido ou revogado.";
    public const string LegacyKeyMessage = "Esta chave não vale mais: o MCP agora é por agente. Crie um token na área MCP do agente.";

    private static readonly TimeSpan LastUsedTouchInterval = TimeSpan.FromMinutes(1);

    private readonly IAgentMcpTokenRepository<AgentMcpToken> _repository;
    private readonly IAgentFunctionLogRepository<AgentFunctionLog> _logRepository;
    private readonly AgentService _agentService;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly ILogger<AgentMcpTokenService> _logger;

    public AgentMcpTokenService(
        IAgentMcpTokenRepository<AgentMcpToken> repository,
        IAgentFunctionLogRepository<AgentFunctionLog> logRepository,
        AgentService agentService,
        IAgentPlanPolicy planPolicy,
        ILogger<AgentMcpTokenService> logger)
    {
        _repository = repository;
        _logRepository = logRepository;
        _agentService = agentService;
        _planPolicy = planPolicy;
        _logger = logger;
    }

    /// <summary>Agente de que o usuario e membro; senao "Agente nao encontrado". Com ensurePlan, exige o MCP no plano.</summary>
    private async Task<Agent> RequireAgentAsync(long agentId, long userId, bool ensurePlan)
    {
        var agent = await _agentService.GetAccessibleByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException(AgentNotFoundMessage);
        if (ensurePlan)
            _planPolicy.Ensure(agent, PlanFeature.Mcp);
        return agent;
    }

    public async Task<(List<AgentMcpToken> Tokens, int ActiveCount)> ListAsync(long agentId, long userId)
    {
        await RequireAgentAsync(agentId, userId, ensurePlan: true);
        var tokens = await _repository.ListByAgentAsync(agentId, ListLimit);
        var active = await _repository.CountActiveAsync(agentId);
        return (tokens, active);
    }

    public async Task<(AgentMcpToken Token, string PlainToken)> CreateAsync(long agentId, long userId, string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxNameLength)
            throw new ArgumentException(InvalidNameMessage);

        await RequireAgentAsync(agentId, userId, ensurePlan: true);

        if (await _repository.CountActiveAsync(agentId) >= MaxActiveTokens)
            throw new InvalidOperationException(LimitMessage);

        var plainToken = AgentMcpToken.GenerateToken();
        var token = new AgentMcpToken
        {
            AgentId = agentId,
            Name = trimmed,
            TokenHash = AgentMcpToken.ComputeHash(plainToken),
            TokenPrefix = AgentMcpToken.ExtractPrefix(plainToken),
            CreatedByUserId = userId,
            Status = AgentMcpToken.StatusActive,
            CreatedAt = DateTime.UtcNow
        };

        var created = await _repository.InsertAsync(token);
        _logger.LogInformation("Token MCP criado: agentMcpTokenId={TokenId} agentId={AgentId} userId={UserId}", created.AgentMcpTokenId, agentId, userId);

        // Devolve com quem criou carregado, para a resposta mostrar o nome.
        var reloaded = await _repository.GetByIdAsync(agentId, created.AgentMcpTokenId) ?? created;
        return (reloaded, plainToken);
    }

    /// <summary>
    /// Revoga (status 0). Idempotente; token de outro agente responde como inexistente. Nao exige o MCP no
    /// plano: revogar continua possivel depois de descer de plano.
    /// </summary>
    public async Task<AgentMcpToken> RevokeAsync(long agentId, long userId, long tokenId)
    {
        await RequireAgentAsync(agentId, userId, ensurePlan: false);

        var token = await _repository.GetByIdAsync(agentId, tokenId)
            ?? throw new KeyNotFoundException(NotFoundMessage);

        if (!token.IsActive)
            return token;

        token.Status = AgentMcpToken.StatusRevoked;
        token.RevokedAt = DateTime.UtcNow;
        var updated = await _repository.UpdateAsync(token);
        _logger.LogInformation("Token MCP revogado: agentMcpTokenId={TokenId} agentId={AgentId} userId={UserId}", tokenId, agentId, userId);
        return updated;
    }

    /// <summary>Registro de uso das funcoes do agente (FR-015), ultimos 90 dias, mais recentes primeiro.</summary>
    public async Task<(List<AgentFunctionLog> Items, int Total, int Page, int PageSize)> GetLogsAsync(long agentId, long userId, int page, int pageSize)
    {
        await RequireAgentAsync(agentId, userId, ensurePlan: true);

        page = Math.Max(page, 1);
        pageSize = pageSize < 1 ? DefaultLogPageSize : Math.Min(pageSize, MaxLogPageSize);
        var since = DateTime.UtcNow.AddDays(-LogRetentionDays);

        var (items, total) = await _logRepository.ListPageAsync(agentId, page, pageSize, since);
        return (items, total, page, pageSize);
    }

    /// <summary>
    /// Autentica o valor do header: token ativo (com o agente carregado), chave antiga por conta ou invalido.
    /// O plano nao e conferido aqui (a listagem de ferramentas continua respondendo; as funcoes recusam).
    /// Atualiza o ultimo uso no maximo uma vez por minuto. Nunca loga o valor.
    /// </summary>
    public async Task<AgentMcpTokenAuthResult> AuthenticateAsync(string? plainToken)
    {
        if (AgentMcpToken.IsLegacyKey(plainToken))
            return AgentMcpTokenAuthResult.Legacy;

        if (!AgentMcpToken.HasExpectedFormat(plainToken))
            return AgentMcpTokenAuthResult.Invalid;

        var token = await _repository.GetActiveByHashAsync(AgentMcpToken.ComputeHash(plainToken!));
        if (token?.Agent == null)
            return AgentMcpTokenAuthResult.Invalid;

        var now = DateTime.UtcNow;
        if (token.LastUsedAt == null || now - token.LastUsedAt.Value >= LastUsedTouchInterval)
        {
            try
            {
                await _repository.TouchLastUsedAsync(token.AgentMcpTokenId, now, LastUsedTouchInterval);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Falha ao gravar o ultimo uso do token MCP {TokenId}: {Error}", token.AgentMcpTokenId, ex.Message);
            }
        }

        return new AgentMcpTokenAuthResult(AgentMcpTokenAuthStatus.Valid, token);
    }
}
