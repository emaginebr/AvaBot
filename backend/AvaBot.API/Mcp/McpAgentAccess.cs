using AvaBot.API.Mcp.Tools;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.API.Mcp;

/// <summary>
/// Resolve o agente de uma ferramenta MCP (feature 028, research R4): o chamador precisa ser membro
/// (senao "Agente nao encontrado") e o plano do agente precisa incluir o MCP; opcionalmente, tambem o
/// recurso da ferramenta (Telegram, WhatsApp, Power BI). Ficam fora: quem_sou_eu, listar_agentes e
/// criar_agente.
/// </summary>
public sealed class McpAgentAccess
{
    private readonly AgentService _agentService;
    private readonly IAgentPlanPolicy _planPolicy;

    public McpAgentAccess(AgentService agentService, IAgentPlanPolicy planPolicy)
    {
        _agentService = agentService;
        _planPolicy = planPolicy;
    }

    public async Task<Agent> ResolveAsync(long agentId, McpCaller caller, PlanFeature? feature = null)
    {
        var agent = await _agentService.GetAccessibleByIdAsync(agentId, caller.UserId)
            ?? throw new KeyNotFoundException(AgentTools.NotFoundMessage);

        _planPolicy.Ensure(agent, PlanFeature.Mcp);
        if (feature.HasValue && feature.Value != PlanFeature.Mcp)
            _planPolicy.Ensure(agent, feature.Value);

        return agent;
    }

    /// <summary>
    /// Confere o MCP no plano so quando o agente e acessivel; caso contrario nao lanca, para a ferramenta
    /// devolver a propria mensagem de "nao encontrado" (ex.: sessao de outra conta).
    /// </summary>
    public async Task EnsureIfAccessibleAsync(long? agentId, McpCaller caller)
    {
        if (agentId == null) return;
        var agent = await _agentService.GetAccessibleByIdAsync(agentId.Value, caller.UserId);
        if (agent != null)
            _planPolicy.Ensure(agent, PlanFeature.Mcp);
    }
}
