using System.Text.Json.Serialization;

namespace AvaBot.DTO;

/// <summary>Membro de um agente (feature 023).</summary>
public class AgentMemberInfo
{
    [JsonPropertyName("userId")]
    public long UserId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("isOwner")]
    public bool IsOwner { get; set; }

    [JsonPropertyName("joinedAt")]
    public DateTime JoinedAt { get; set; }
}

public class AgentInviteInsertInfo
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>Convite pendente, visto por um membro do agente. O token permite copiar o link de novo.</summary>
public class AgentInviteInfo
{
    [JsonPropertyName("agentInviteId")]
    public long AgentInviteId { get; set; }

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("invitedByName")]
    public string? InvitedByName { get; set; }

    [JsonPropertyName("expiresAt")]
    public DateTime ExpiresAt { get; set; }

    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    /// <summary>
    /// Resultado do email do convite (feature 025): "sent", "failed" ou "disabled". So vem na
    /// criacao e na renovacao; na listagem e null.
    /// </summary>
    [JsonPropertyName("emailStatus")]
    public string? EmailStatus { get; set; }
}

/// <summary>Resumo publico de um convite valido, mostrado a quem abre o link.</summary>
public class InvitePreviewInfo
{
    [JsonPropertyName("agentName")]
    public string AgentName { get; set; } = string.Empty;

    [JsonPropertyName("invitedByName")]
    public string? InvitedByName { get; set; }

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("expiresAt")]
    public DateTime ExpiresAt { get; set; }
}
