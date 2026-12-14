using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>Feature 040: perguntas e conexoes recusadas por dia, canal e motivo (ChatRefusalReason.ToKey()).</summary>
public class ChatBlock
{
    public long AgentId { get; set; }
    public DateOnly Day { get; set; }
    public AiUsageChannel Channel { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int BlockedCount { get; set; }

    public Agent? Agent { get; set; }
}
