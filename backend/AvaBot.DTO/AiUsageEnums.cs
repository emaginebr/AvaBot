namespace AvaBot.DTO;

/// <summary>Tipo de uso de uma consulta ao provedor de IA (feature 026). Valores novos entram no fim.</summary>
public enum AiUsageType
{
    Chat = 1,
    SearchRewrite = 2,
    AgentTest = 3,
    KnowledgeIngestion = 4
}

/// <summary>Canal de origem de uma consulta ao provedor de IA (feature 026). Valores novos entram no fim.</summary>
public enum AiUsageChannel
{
    Web = 1,
    Widget = 2,
    Telegram = 3,
    Whatsapp = 4,
    Panel = 5,
    Mcp = 6
}

public static class AiUsageChannelNames
{
    /// <summary>Nome do canal na API (feature 027): web, widget, telegram, whatsapp, panel, mcp.</summary>
    public static string? ToKey(AiUsageChannel? channel) => channel?.ToString().ToLowerInvariant();

    /// <summary>Feature 040: canais abertos ao publico (site, widget, Telegram e WhatsApp), sujeitos aos limites e ao teto diario.</summary>
    public static bool IsPublic(AiUsageChannel? channel) =>
        channel is AiUsageChannel.Web or AiUsageChannel.Widget or AiUsageChannel.Telegram or AiUsageChannel.Whatsapp;
}
