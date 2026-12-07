using System.Text.Json.Serialization;

namespace AvaBot.DTO;

public class ChatSessionInfo
{
    [JsonPropertyName("chatSessionId")] public long ChatSessionId { get; set; }
    [JsonPropertyName("agentId")] public long? AgentId { get; set; }
    [JsonPropertyName("userName")] public string? UserName { get; set; }
    [JsonPropertyName("userEmail")] public string? UserEmail { get; set; }
    [JsonPropertyName("userPhone")] public string? UserPhone { get; set; }
    [JsonPropertyName("startedAt")] public DateTime StartedAt { get; set; }
    [JsonPropertyName("endedAt")] public DateTime? EndedAt { get; set; }
    [JsonPropertyName("resumeToken")] public string ResumeToken { get; set; } = string.Empty;
    [JsonPropertyName("messageCount")] public int MessageCount { get; set; }
    /// <summary>Canal de origem (feature 027): web, widget, telegram, whatsapp, panel ou null nas antigas.</summary>
    [JsonPropertyName("channel")] public string? Channel { get; set; }
}

public class ChatSessionResumeInfo
{
    [JsonPropertyName("chatSessionId")] public long ChatSessionId { get; set; }
    [JsonPropertyName("agentId")] public long? AgentId { get; set; }
    [JsonPropertyName("userName")] public string? UserName { get; set; }
    [JsonPropertyName("userEmail")] public string? UserEmail { get; set; }
    [JsonPropertyName("userPhone")] public string? UserPhone { get; set; }
    [JsonPropertyName("resumeToken")] public string ResumeToken { get; set; } = string.Empty;
    [JsonPropertyName("startedAt")] public DateTime StartedAt { get; set; }
    [JsonPropertyName("endedAt")] public DateTime? EndedAt { get; set; }
    [JsonPropertyName("messageCount")] public int MessageCount { get; set; }
    [JsonPropertyName("messages")] public List<ChatMessageInfo> Messages { get; set; } = new();
}

public class ChatMessageInfo
{
    [JsonPropertyName("chatMessageId")] public long ChatMessageId { get; set; }
    [JsonPropertyName("chatSessionId")] public long? ChatSessionId { get; set; }
    [JsonPropertyName("senderType")] public int SenderType { get; set; }
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
}

public class ChatSessionStartInfo
{
    [JsonPropertyName("userName")] public string? UserName { get; set; }
    [JsonPropertyName("userEmail")] public string? UserEmail { get; set; }
    [JsonPropertyName("userPhone")] public string? UserPhone { get; set; }
    /// <summary>"panel" (com JWT de membro) ou "widget"; vazio vale "web" (feature 027).</summary>
    [JsonPropertyName("channel")] public string? Channel { get; set; }
}

public class PaginatedResult<T>
{
    [JsonPropertyName("items")] public List<T> Items { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("page")] public int Page { get; set; }
    [JsonPropertyName("maxPage")] public int MaxPage { get; set; }
}
