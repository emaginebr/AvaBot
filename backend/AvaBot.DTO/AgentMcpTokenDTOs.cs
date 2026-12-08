using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Tokens de acesso MCP do agente (feature 029, contracts/api.md). Nunca carregam o hash; o valor em
// claro so existe em AgentMcpTokenCreatedInfo.Token, na resposta da criacao.

public class AgentMcpTokenInfo
{
    [JsonPropertyName("agentMcpTokenId")]
    public long AgentMcpTokenId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("tokenPrefix")]
    public string TokenPrefix { get; set; } = string.Empty;

    /// <summary>Nome de quem criou; nulo se a conta nao existe mais.</summary>
    [JsonPropertyName("createdBy")]
    public string? CreatedBy { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    [JsonPropertyName("lastUsedAt")]
    public DateTime? LastUsedAt { get; set; }

    /// <summary>active ou revoked.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "active";

    [JsonPropertyName("revokedAt")]
    public DateTime? RevokedAt { get; set; }
}

public class AgentMcpTokenInsertInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

/// <summary>Resposta da criacao: o item da lista mais o valor completo (so aqui) e o endereco do servidor MCP.</summary>
public class AgentMcpTokenCreatedInfo : AgentMcpTokenInfo
{
    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    [JsonPropertyName("serverUrl")]
    public string ServerUrl { get; set; } = string.Empty;
}

public class AgentMcpTokenListInfo
{
    [JsonPropertyName("tokens")]
    public List<AgentMcpTokenInfo> Tokens { get; set; } = new();

    [JsonPropertyName("activeCount")]
    public int ActiveCount { get; set; }

    [JsonPropertyName("maxActive")]
    public int MaxActive { get; set; }
}

/// <summary>Uma funcao executada pelo token ou pelo chat do painel (FR-015). Sem argumentos nem resultado.</summary>
public class AgentFunctionLogInfo
{
    [JsonPropertyName("functionName")]
    public string FunctionName { get; set; } = string.Empty;

    /// <summary>token ou panel.</summary>
    [JsonPropertyName("source")]
    public string Source { get; set; } = "token";

    /// <summary>Nome do token (source = token) ou da pessoa (source = panel).</summary>
    [JsonPropertyName("author")]
    public string? Author { get; set; }

    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }
}

public class AgentFunctionLogPageInfo
{
    [JsonPropertyName("items")]
    public List<AgentFunctionLogInfo> Items { get; set; } = new();

    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }

    [JsonPropertyName("total")]
    public int Total { get; set; }
}

// ------------------------------------------------------------------ quem_sou_eu (FR-005)

/// <summary>Resposta de quem_sou_eu: o agente operado e quem age (o token ou a pessoa do painel).</summary>
public class AgentFunctionIdentityInfo
{
    [JsonPropertyName("agente")]
    public AgentFunctionIdentityAgentInfo Agente { get; set; } = new();

    /// <summary>Preenchido quando a chamada vem de um token do agente.</summary>
    [JsonPropertyName("token")]
    public AgentFunctionIdentityTokenInfo? Token { get; set; }

    /// <summary>Preenchido quando a chamada vem do chat do painel.</summary>
    [JsonPropertyName("usuario")]
    public AgentFunctionIdentityUserInfo? Usuario { get; set; }
}

public class AgentFunctionIdentityAgentInfo
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("nome")]
    public string Nome { get; set; } = string.Empty;

    [JsonPropertyName("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonPropertyName("plano")]
    public AgentMcpPlanInfo Plano { get; set; } = new();

    [JsonPropertyName("recursos")]
    public PlanFeaturesInfo Recursos { get; set; } = new();
}

public class AgentFunctionIdentityTokenInfo
{
    [JsonPropertyName("nome")]
    public string Nome { get; set; } = string.Empty;
}

public class AgentFunctionIdentityUserInfo
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("nome")]
    public string Nome { get; set; } = string.Empty;
}
