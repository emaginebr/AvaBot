using AvaBot.DTO;

namespace AvaBot.Domain.Models;

public class ChatSession
{
    public long ChatSessionId { get; set; }
    public long? AgentId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public string? UserPhone { get; set; }
    public string ResumeToken { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    /// <summary>Canal de origem (feature 027); nulo nas sessoes anteriores.</summary>
    public AiUsageChannel? Channel { get; set; }
    /// <summary>
    /// Pessoa logada que abriu a conversa do painel (feature 029); so preenchido por POST sessions com o
    /// canal painel. E o que libera as funcoes do agente e exige o JWT no WebSocket.
    /// </summary>
    public long? PanelUserId { get; set; }
    /// <summary>Feature 040: origem da sessao publica do site (so para a operacao; nunca sai em DTO).</summary>
    public string? ClientIp { get; set; }
    public string? UserAgent { get; set; }
    public string? OriginSite { get; set; }

    public Agent? Agent { get; set; }
    public User? PanelUser { get; set; }
    public ICollection<ChatMessage> ChatMessages { get; set; } = new List<ChatMessage>();
}
