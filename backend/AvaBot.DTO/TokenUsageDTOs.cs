using System.Text.Json.Serialization;

namespace AvaBot.DTO;

/// <summary>Resumo do consumo de tokens do dashboard (feature 026, GET usage/summary).</summary>
public class TokenUsageSummaryInfo
{
    [JsonPropertyName("days")] public int Days { get; set; }
    [JsonPropertyName("from")] public string From { get; set; } = string.Empty;
    [JsonPropertyName("to")] public string To { get; set; } = string.Empty;
    [JsonPropertyName("total")] public TokenUsageTotalInfo Total { get; set; } = new();
    [JsonPropertyName("previousTotalTokens")] public long PreviousTotalTokens { get; set; }
    [JsonPropertyName("changeRatio")] public double? ChangeRatio { get; set; }
    [JsonPropertyName("daily")] public List<TokenUsageDayInfo> Daily { get; set; } = new();
    [JsonPropertyName("byAgent")] public List<TokenUsageAgentInfo> ByAgent { get; set; } = new();
    [JsonPropertyName("byType")] public List<TokenUsageTypeInfo> ByType { get; set; } = new();
}

public class TokenUsageTotalInfo
{
    [JsonPropertyName("inputTokens")] public long InputTokens { get; set; }
    [JsonPropertyName("outputTokens")] public long OutputTokens { get; set; }
    [JsonPropertyName("totalTokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("requests")] public int Requests { get; set; }
}

public class TokenUsageDayInfo
{
    [JsonPropertyName("date")] public string Date { get; set; } = string.Empty;
    [JsonPropertyName("inputTokens")] public long InputTokens { get; set; }
    [JsonPropertyName("outputTokens")] public long OutputTokens { get; set; }
    [JsonPropertyName("totalTokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("requests")] public int Requests { get; set; }
}

public class TokenUsageAgentInfo
{
    [JsonPropertyName("agentId")] public long AgentId { get; set; }
    [JsonPropertyName("agentName")] public string AgentName { get; set; } = string.Empty;
    [JsonPropertyName("totalTokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("share")] public double Share { get; set; }
}

public class TokenUsageTypeInfo
{
    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;
    [JsonPropertyName("totalTokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("share")] public double Share { get; set; }
}
