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
