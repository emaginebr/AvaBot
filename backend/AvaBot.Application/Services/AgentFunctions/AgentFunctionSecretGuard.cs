using System.Text.Json;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Guarda de segredos (FR-014): uma chamada cujos argumentos tragam um campo de credencial e recusada por
/// inteiro, antes de a funcao rodar, para que nada seja gravado. Vale para o token e para o chat do painel.
/// </summary>
public static class AgentFunctionSecretGuard
{
    public static readonly HashSet<string> ForbiddenKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "openAIApiKey", "removeOpenAIApiKey", "apiKey",
        "telegramBotToken", "telegramWebhookSecret", "whatsappToken",
        "tenantId", "directoryId", "clientId", "appId", "clientSecret",
        "secret", "token", "password", "senha"
    };

    public static string RefusalMessage(string fieldName) =>
        "Credenciais (chave de API do modelo, Directory ID, App ID e segredo do Power BI, tokens do Telegram e do WhatsApp) " +
        "sao informadas apenas pelo usuario no painel, em Agentes > (agente) > Configuracoes, Power BI ou Telegram. " +
        $"Nenhum campo desta chamada foi gravado. Remova o campo '{fieldName}' e repita a operacao.";

    public static string? FindForbiddenKey(IEnumerable<string>? keys)
    {
        if (keys == null) return null;
        return keys.FirstOrDefault(ForbiddenKeys.Contains);
    }

    public static string? FindForbiddenKey(JsonElement arguments)
    {
        return arguments.ValueKind == JsonValueKind.Object
            ? FindForbiddenKey(arguments.EnumerateObject().Select(p => p.Name))
            : null;
    }
}
