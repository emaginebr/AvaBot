using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Pacotes de tokens (feature 028). Feature 032: o pacote so e registrado na confirmacao do pagamento
/// (PaymentApplyService -> CreditAsync). Feature 033: o saldo vira um lote com validade (TokenLotService); aqui fica
/// so o registro do pacote.
/// </summary>
public class TokenPackService
{
    /// <summary>Feature 035 (FR-001): pacote fora do catalogo (ex.: o antigo de 1 milhao) responde 400 com esta mensagem.</summary>
    public const string InvalidPackMessage = "Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.";
    public const int ListLimit = 50;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentTokenPackRepository<AgentTokenPack> _packs;
    private readonly ILogger<TokenPackService> _logger;

    public TokenPackService(
        IAgentRepository<Agent> agents,
        IAgentTokenPackRepository<AgentTokenPack> packs,
        ILogger<TokenPackService> logger)
    {
        _agents = agents;
        _packs = packs;
        _logger = logger;
    }

    /// <summary>
    /// Feature 032 (T017): grava o AgentTokenPack de um pacote ja pago (feature 033: o lote e criado pelo
    /// TokenLotService na mesma transacao). Chamado so por
    /// PaymentApplyService, dentro da transacao dele (a compra ja existe e o email sai depois do commit). Nao ha
    /// mais credito direto pela API: a compra passa pelo pagamento (TokenCheckoutService).
    /// </summary>
    public async Task CreditAsync(long agentId, long tokens, long userId, DateTime now)
    {
        if (tokens <= 0)
            throw new ArgumentException(InvalidPackMessage);

        await _packs.AddAsync(new AgentTokenPack
        {
            AgentId = agentId,
            Tokens = tokens,
            AddedByUserId = userId,
            CreatedAt = now
        });

        _logger.LogInformation("Pacote de {Tokens} tokens registrado para o agente {AgentId} (compra do usuario {UserId}).", tokens, agentId, userId);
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
