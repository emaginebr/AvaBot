using AvaBot.Application.Services.Email;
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
    private readonly AgentPurchaseService _purchases;
    private readonly IUserRepository<User> _users;
    private readonly IEmailNotificationService _emails;
    private readonly ILogger<TokenPackService> _logger;
    private readonly IUnitOfWork? _unitOfWork;

    public TokenPackService(
        IAgentRepository<Agent> agents,
        IAgentTokenPackRepository<AgentTokenPack> packs,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        ITokenQuotaService quota,
        IAgentPlanPolicy policy,
        AgentPurchaseService purchases,
        IUserRepository<User> users,
        IEmailNotificationService emails,
        ILogger<TokenPackService> logger,
        IUnitOfWork? unitOfWork = null)
    {
        _agents = agents;
        _packs = packs;
        _balances = balances;
        _quota = quota;
        _policy = policy;
        _purchases = purchases;
        _users = users;
        _emails = emails;
        _logger = logger;
        _unitOfWork = unitOfWork;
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

        var now = DateTime.UtcNow;
        // Feature 031 (research R6): saldo, pacote e compra numa transacao so; o email vai para a fila depois.
        async Task Work()
        {
            await _balances.AddExtraAsync(agent.AgentId, tokens);
            await _packs.AddAsync(new AgentTokenPack
            {
                AgentId = agent.AgentId,
                Tokens = tokens,
                AddedByUserId = userId,
                CreatedAt = now
            });
            await _purchases.RecordTokenPackAsync(agent, tokens, userId, now);
        }

        if (_unitOfWork == null)
            await Work();
        else
            await _unitOfWork.ExecuteInTransactionAsync(Work);

        _logger.LogInformation("Pacote de {Tokens} tokens adicionado ao agente {AgentId} pelo usuario {UserId}.", tokens, agent.AgentId, userId);
        var status = await _quota.GetStatusAsync(agent.AgentId, agent.AiMode == AiMode.AvaBot);

        await NotifyTokensPurchasedAsync(agent, tokens, status?.ExtraTokens ?? 0, userId, now);
        return status;
    }

    // Email so para o dono (Q1 = A). Hoje o dono e quem compra. Nunca lanca.
    private async Task NotifyTokensPurchasedAsync(Agent agent, long tokens, long extraBalance, long actorUserId, DateTime now)
    {
        try
        {
            var ownerId = agent.OwnerUserId ?? actorUserId;
            var owner = agent.Owner?.UserId == ownerId ? agent.Owner : await _users.GetByIdAsync(ownerId);
            if (owner == null)
                return;
            var actor = actorUserId == owner.UserId ? owner : await _users.GetByIdAsync(actorUserId);

            _emails.EnqueueTokensPurchased(owner, agent, tokens, extraBalance, actor?.Name ?? owner.Name, now);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email de compra de tokens do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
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
