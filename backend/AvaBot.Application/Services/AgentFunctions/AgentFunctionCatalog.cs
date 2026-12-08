using AvaBot.Application.Services.AgentFunctions.Functions;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Catalogo unico das funcoes do agente (feature 029, research R1). Sem dependencias: e montado na subida
/// (o servidor MCP registra uma ferramenta por funcao) e registrado como singleton.
/// </summary>
public sealed class AgentFunctionCatalog
{
    private static readonly Lazy<AgentFunctionCatalog> DefaultInstance = new(() => new AgentFunctionCatalog(BuildAll()));

    public static AgentFunctionCatalog Default => DefaultInstance.Value;

    private readonly Dictionary<string, IAgentFunction> _byName;

    public AgentFunctionCatalog(IEnumerable<IAgentFunction> functions)
    {
        All = functions.ToList();
        _byName = new Dictionary<string, IAgentFunction>(StringComparer.Ordinal);

        foreach (var function in All)
        {
            if (string.IsNullOrWhiteSpace(function.Name))
                throw new InvalidOperationException("Funcao do agente sem nome.");
            if (!_byName.TryAdd(function.Name, function))
                throw new InvalidOperationException($"Funcao do agente duplicada: {function.Name}.");
        }
    }

    public IReadOnlyList<IAgentFunction> All { get; }

    /// <summary>Funcoes do MCP por token (FR-005, FR-008).</summary>
    public IReadOnlyList<IAgentFunction> ForToken() => All.Where(f => f.AvailableToToken).ToList();

    /// <summary>Funcoes do chat do painel (FR-009): sem testar_agente.</summary>
    public IReadOnlyList<IAgentFunction> ForPanel() => All.Where(f => f.AvailableToPanel).ToList();

    public IAgentFunction? Find(string? name) =>
        name != null && _byName.TryGetValue(name, out var function) ? function : null;

    public static IEnumerable<IAgentFunction> BuildAll() =>
        AgentInfoFunctions.All()
            .Concat(AiModelFunctions.All())
            .Concat(ConversationFunctions.All())
            .Concat(PowerBIFunctions.All())
            .Concat(ChannelFunctions.All())
            .Concat(WhatsappAccessFunctions.All())
            .Concat(KnowledgeFunctions.All());
}
