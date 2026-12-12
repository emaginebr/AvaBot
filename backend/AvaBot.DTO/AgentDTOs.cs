using System.Text.Json.Serialization;

namespace AvaBot.DTO;

public class AgentInfo
{
    [JsonPropertyName("agentId")]
    public long AgentId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    // Feature 027: modelo efetivo (no modo AvaBot, o do sistema). Prompt e chave ficam em "Modelos de IA".
    [JsonPropertyName("aiMode")]
    public string AiMode { get; set; } = "avabot";

    [JsonPropertyName("aiProvider")]
    public string? AiProvider { get; set; }

    [JsonPropertyName("aiModel")]
    public string? AiModel { get; set; }

    [JsonPropertyName("status")]
    public int Status { get; set; }

    [JsonPropertyName("collectName")]
    public bool CollectName { get; set; }

    [JsonPropertyName("collectEmail")]
    public bool CollectEmail { get; set; }

    [JsonPropertyName("collectPhone")]
    public bool CollectPhone { get; set; }

    [JsonPropertyName("telegramBotName")]
    public string? TelegramBotName { get; set; }

    // Credenciais nunca saem da API: so o indicador de presenca (constitution, Autenticacao e Seguranca).
    [JsonPropertyName("hasTelegramBotToken")]
    public bool HasTelegramBotToken { get; set; }

    [JsonPropertyName("hasTelegramWebhookSecret")]
    public bool HasTelegramWebhookSecret { get; set; }

    [JsonPropertyName("hasWhatsappToken")]
    public bool HasWhatsappToken { get; set; }

    [JsonPropertyName("powerBIEnabled")]
    public bool PowerBIEnabled { get; set; }

    // Papel de quem pediu (feature 023): so o dono suspende/reativa e remove membros.
    [JsonPropertyName("isOwner")]
    public bool IsOwner { get; set; }

    [JsonPropertyName("ownerName")]
    public string? OwnerName { get; set; }

    // Feature 028: plano do agente e valores efetivos (nome e imagem exibidos ao visitante).
    [JsonPropertyName("planKey")]
    public string PlanKey { get; set; } = string.Empty;

    [JsonPropertyName("planName")]
    public string PlanName { get; set; } = string.Empty;

    [JsonPropertyName("billingCycle")]
    public string BillingCycle { get; set; } = "monthly";

    /// <summary>"Ava" quando o plano nao tem customBranding; senao, o nome.</summary>
    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Nulo: sem imagem ou plano sem customBranding (o cliente usa a imagem padrao).</summary>
    [JsonPropertyName("imageUrl")]
    public string? ImageUrl { get; set; }

    /// <summary>Feature 030: chave da imagem pronta escolhida (nula = imagem propria ou padrao).</summary>
    [JsonPropertyName("imagePreset")]
    public string? ImagePreset { get; set; }

    // Feature 039: aparencia do widget. Cor e mensagem nulas = padrao.
    [JsonPropertyName("widgetColor")]
    public string? WidgetColor { get; set; }

    /// <summary>1 grande, 2 pequeno, 3 redondo.</summary>
    [JsonPropertyName("widgetAvatarStyle")]
    public int WidgetAvatarStyle { get; set; } = 1;

    [JsonPropertyName("widgetAllowClose")]
    public bool WidgetAllowClose { get; set; }

    [JsonPropertyName("widgetGreeting")]
    public string? WidgetGreeting { get; set; }

    [JsonPropertyName("features")]
    public PlanFeaturesInfo Features { get; set; } = new();

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// Feature 032, so na resposta da criacao: o agente nasce no Gratuito e o plano pago pedido precisa ser assinado
    /// (planKey e billingCycle pedidos). Omitido nas demais respostas.
    /// </summary>
    [JsonPropertyName("requiresPayment")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RequiresPaymentInfo? RequiresPayment { get; set; }
}

public class AgentInsertInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("collectName")]
    public bool CollectName { get; set; }

    [JsonPropertyName("collectEmail")]
    public bool CollectEmail { get; set; }

    [JsonPropertyName("collectPhone")]
    public bool CollectPhone { get; set; }

    [JsonPropertyName("telegramBotName")]
    public string? TelegramBotName { get; set; }

    /// <summary>Na edicao, vazio mantem o token salvo; para apagar, use <see cref="RemoveTelegramBotToken"/>.</summary>
    [JsonPropertyName("telegramBotToken")]
    public string? TelegramBotToken { get; set; }

    [JsonPropertyName("removeTelegramBotToken")]
    public bool RemoveTelegramBotToken { get; set; }

    // Feature 028: so na criacao (a troca e em PUT agents/{id}/plan); ignorados na edicao.
    [JsonPropertyName("planKey")]
    public string? PlanKey { get; set; }

    /// <summary>monthly | annual.</summary>
    [JsonPropertyName("billingCycle")]
    public string? BillingCycle { get; set; }

    // Feature 039: aparencia do widget. Ausente (nulo) mantem o valor atual; cor/mensagem vazias voltam ao padrao.
    [JsonPropertyName("widgetColor")]
    public string? WidgetColor { get; set; }

    /// <summary>1 grande, 2 pequeno, 3 redondo.</summary>
    [JsonPropertyName("widgetAvatarStyle")]
    public int? WidgetAvatarStyle { get; set; }

    [JsonPropertyName("widgetAllowClose")]
    public bool? WidgetAllowClose { get; set; }

    [JsonPropertyName("widgetGreeting")]
    public string? WidgetGreeting { get; set; }
}

public class TelegramWebhookInfo
{
    [JsonPropertyName("agentId")]
    public long AgentId { get; set; }

    [JsonPropertyName("agentSlug")]
    public string AgentSlug { get; set; } = string.Empty;

    [JsonPropertyName("webhookUrl")]
    public string? WebhookUrl { get; set; }

    [JsonPropertyName("isConfigured")]
    public bool IsConfigured { get; set; }
}

public class AgentChatConfigInfo
{
    [JsonPropertyName("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("collectName")]
    public bool CollectName { get; set; }

    [JsonPropertyName("collectEmail")]
    public bool CollectEmail { get; set; }

    [JsonPropertyName("collectPhone")]
    public bool CollectPhone { get; set; }

    // Feature 028: nome e imagem efetivos; nunca o plano.
    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("imageUrl")]
    public string? ImageUrl { get; set; }

    // Feature 039: aparencia do widget, ja com os padroes aplicados (so dados de exibicao).
    [JsonPropertyName("color")]
    public string Color { get; set; } = string.Empty;

    /// <summary>large | small | round.</summary>
    [JsonPropertyName("avatarStyle")]
    public string AvatarStyle { get; set; } = string.Empty;

    [JsonPropertyName("allowClose")]
    public bool AllowClose { get; set; }

    [JsonPropertyName("greeting")]
    public string Greeting { get; set; } = string.Empty;
}

public class AgentTestQuestionInfo
{
    [JsonPropertyName("query")]
    public string Query { get; set; } = string.Empty;

    // Mensagens anteriores da conversa (calibracao de conversas, feature 015); opcional.
    [JsonPropertyName("history")]
    public List<AgentTestMessageInfo>? History { get; set; }
}

public class AgentTestResultInfo
{
    [JsonPropertyName("searchQuery")]
    public string SearchQuery { get; set; } = string.Empty;

    [JsonPropertyName("searchResults")]
    public List<string> SearchResults { get; set; } = new();

    [JsonPropertyName("systemPrompt")]
    public string SystemPrompt { get; set; } = string.Empty;

    [JsonPropertyName("messages")]
    public List<AgentTestMessageInfo> Messages { get; set; } = new();

    [JsonPropertyName("assistantResponse")]
    public string AssistantResponse { get; set; } = string.Empty;

    [JsonPropertyName("powerBIQueries")]
    public List<AgentTestPowerBIQueryInfo> PowerBIQueries { get; set; } = new();

    [JsonPropertyName("chatModel")]
    public string ChatModel { get; set; } = string.Empty;

    [JsonPropertyName("powerBIAvailable")]
    public bool PowerBIAvailable { get; set; }

    [JsonPropertyName("powerBIDatasets")]
    public List<string> PowerBIDatasets { get; set; } = new();

    [JsonPropertyName("maxQueryAttempts")]
    public int? MaxQueryAttempts { get; set; }

    [JsonPropertyName("historyOmittedCount")]
    public int HistoryOmittedCount { get; set; }

    [JsonPropertyName("trace")]
    public AgentTestTraceInfo Trace { get; set; } = new();
}

public class AgentTestMessageInfo
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;
}

// Rastreamento por rodada do modelo no teste de agente (relatorio de calibracao, feature 015).
public class AgentTestTraceInfo
{
    [JsonPropertyName("rounds")]
    public List<AgentTestTraceRoundInfo> Rounds { get; set; } = new();

    [JsonPropertyName("error")]
    public string? Error { get; set; }
}

public class AgentTestTraceRoundInfo
{
    [JsonPropertyName("number")]
    public int Number { get; set; }

    [JsonPropertyName("messages")]
    public List<AgentTestTraceMessageInfo> Messages { get; set; } = new();

    [JsonPropertyName("toolsOffered")]
    public bool ToolsOffered { get; set; }

    [JsonPropertyName("toolChoiceNone")]
    public bool ToolChoiceNone { get; set; }

    [JsonPropertyName("finishReason")]
    public string FinishReason { get; set; } = string.Empty;

    [JsonPropertyName("responseText")]
    public string? ResponseText { get; set; }

    [JsonPropertyName("toolCalls")]
    public List<AgentTestTraceToolCallInfo> ToolCalls { get; set; } = new();

    [JsonPropertyName("inputTokens")]
    public int? InputTokens { get; set; }

    [JsonPropertyName("outputTokens")]
    public int? OutputTokens { get; set; }

    [JsonPropertyName("durationMs")]
    public long DurationMs { get; set; }
}

public class AgentTestTraceMessageInfo
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;

    [JsonPropertyName("toolCalls")]
    public List<AgentTestTraceToolCallInfo>? ToolCalls { get; set; }

    [JsonPropertyName("toolCallId")]
    public string? ToolCallId { get; set; }
}

public class AgentTestTraceToolCallInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("argumentsJson")]
    public string ArgumentsJson { get; set; } = string.Empty;

    [JsonPropertyName("result")]
    public string? Result { get; set; }

    [JsonPropertyName("durationMs")]
    public long? DurationMs { get; set; }
}

public class WhatsappQrCodeInfo
{
    [JsonPropertyName("agentSlug")]
    public string AgentSlug { get; set; } = string.Empty;

    [JsonPropertyName("qrCode")]
    public string QrCode { get; set; } = string.Empty;
}

public class WhatsappStatusInfo
{
    [JsonPropertyName("agentSlug")]
    public string AgentSlug { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("isConnected")]
    public bool IsConnected { get; set; }

    /// <summary>QR Code atual (data URL) enquanto a sessao aguarda o pareamento; null nos demais estados.</summary>
    [JsonPropertyName("qrCode")]
    public string? QrCode { get; set; }
}

public class Result<T>
{
    [JsonPropertyName("sucesso")]
    public bool Sucesso { get; set; }

    [JsonPropertyName("mensagem")]
    public string Mensagem { get; set; } = string.Empty;

    [JsonPropertyName("erros")]
    public string[] Erros { get; set; } = Array.Empty<string>();

    [JsonPropertyName("dados")]
    public T? Dados { get; set; }

    public static Result<T> Success(T data, string message = "Operacao realizada com sucesso")
    {
        return new Result<T> { Sucesso = true, Mensagem = message, Dados = data };
    }

    public static Result<T> Failure(string message, string[]? errors = null)
    {
        return new Result<T> { Sucesso = false, Mensagem = message, Erros = errors ?? Array.Empty<string>() };
    }
}
