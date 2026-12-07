using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>Contexto de uma consulta ao provedor de IA, informado por quem chama (feature 026).</summary>
public sealed class AiUsageContext
{
    public AiUsageType Type { get; init; }
    public AiUsageChannel? Channel { get; init; }
    public long? ChatSessionId { get; init; }
}
