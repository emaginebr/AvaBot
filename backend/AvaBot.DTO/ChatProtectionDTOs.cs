namespace AvaBot.DTO;

/// <summary>
/// Feature 040: origem de uma conversa publica, lida pela API (o visitante nao a informa). LimitKey e a chave dos
/// limites por origem (IPv6 reduzido ao prefixo /64).
/// </summary>
public sealed record ClientOrigin(string? Ip, string? LimitKey, string? UserAgent, string? Site);

/// <summary>Feature 040: teto diario do canal publico e o consumo de hoje (GET agents/{id}/chat-protection).</summary>
public class ChatProtectionInfo
{
    public int DailyCapPercent { get; set; }
    public bool IsDefaultCap { get; set; }
    public int DefaultCapPercent { get; set; }
    public long DailyCapTokens { get; set; }
    public long TodayPublicTokens { get; set; }
    public bool CapReachedToday { get; set; }
    public bool CanEdit { get; set; }
}

/// <summary>Feature 040: novo teto diario (1 a 100), ou nulo para voltar ao padrao.</summary>
public class ChatProtectionUpdateInfo
{
    public int? DailyCapPercent { get; set; }
}

/// <summary>Feature 040: perguntas recusadas num periodo, por motivo e por canal.</summary>
public class ChatBlocksPeriodInfo
{
    public int Total { get; set; }
    public Dictionary<string, int> ByReason { get; set; } = new();
    public Dictionary<string, int> ByChannel { get; set; } = new();
}

/// <summary>Feature 040: bloqueios de hoje e dos ultimos dias (GET agents/{id}/chat-blocks).</summary>
public class ChatBlocksSummaryInfo
{
    public int Days { get; set; }
    public ChatBlocksPeriodInfo Today { get; set; } = new();
    public ChatBlocksPeriodInfo Period { get; set; } = new();
}
