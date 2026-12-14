namespace AvaBot.Domain.Models;

/// <summary>
/// Feature 040: consumo do canal publico (site, widget, Telegram e WhatsApp) de um agente num dia de Brasilia, para o
/// teto diario, e o controle dos e-mails ao dono (no maximo um de cada por dia).
/// </summary>
public class AgentDailyUsage
{
    public long AgentId { get; set; }
    public DateOnly Day { get; set; }
    public long PublicTokens { get; set; }
    public DateTime? LowBalanceNotifiedAt { get; set; }
    public DateTime? ExhaustedNotifiedAt { get; set; }
    public DateTime? DailyCapNotifiedAt { get; set; }

    public Agent? Agent { get; set; }
}
