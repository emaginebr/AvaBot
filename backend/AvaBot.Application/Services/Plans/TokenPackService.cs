using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Pacotes de tokens avulsos (feature 028, research R8). Sem pagamento nesta fase: o pacote e creditado
/// na hora, soma ao saldo avulso do agente e nao expira.
/// </summary>
public class TokenPackService
{
    public const string InvalidPackMessage = "Escolha um pacote da lista.";
    public const int ListLimit = 50;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentTokenPackRepository<AgentTokenPack> _packs;
    private readonly IAgentTokenBalanceRepository<AgentTokenBalance> _balances;
    private readonly ITokenQuotaService _quota;
    private readonly IAgentPlanPolicy _policy;
    private readonly ILogger<TokenPackService> _logger;

    public TokenPackService(
        IAgentRepository<Agent> agents,
        IAgentTokenPackRepository<AgentTokenPack> packs,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        ITokenQuotaService quota,
        IAgentPlanPolicy policy,
        ILogger<TokenPackService> logger)
    {
        _agents = agents;
        _packs = packs;
        _balances = balances;
        _quota = quota;
        _policy = policy;
        _logger = logger;
    }

    /// <summary>Credita um pacote. So o dono; so os valores de Plans:TokenPacks. Devolve o saldo atualizado.</summary>
    public async Task<TokenQuotaInfo> AddAsync(long agentId, long userId, long tokens)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        if (tokens <= 0 || !_policy.Catalog.TokenPacks.Contains(tokens))
            throw new ArgumentException(InvalidPackMessage);

        await _balances.AddExtraAsync(agent.AgentId, tokens);
        await _packs.AddAsync(new AgentTokenPack
        {
            AgentId = agent.AgentId,
            Tokens = tokens,
            AddedByUserId = userId,
            CreatedAt = DateTime.UtcNow
        });

        _logger.LogInformation("Pacote de {Tokens} tokens adicionado ao agente {AgentId} pelo usuario {UserId}.", tokens, agent.AgentId, userId);
        return await _quota.GetStatusAsync(agent.AgentId, agent.AiMode == AiMode.AvaBot);
    }

    /// <summary>Pacotes do agente, mais recentes primeiro (ate 50). Qualquer membro.</summary>
    public async Task<TokenPackListInfo> ListAsync(long agentId, long userId)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");

        var packs = await _packs.ListByAgentAsync(agent.AgentId, ListLimit);
        return new TokenPackListInfo
        {
            Packs = packs.Select(p => new TokenPackInfo
            {
                Tokens = p.Tokens,
                AddedBy = p.AddedBy?.Name,
                CreatedAt = p.CreatedAt
            }).ToList()
        };
    }
}
