using AvaBot.Application.Services.Plans;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Converte as excecoes dos services nas mensagens em portugues que o assistente le. Qualquer excecao fora
/// do mapa vira a mensagem generica; o detalhe fica so no log do servidor.
/// </summary>
public static class AgentFunctionErrors
{
    public static string InternalErrorMessage(string functionName) =>
        $"Erro interno ao executar {functionName}. Tente de novo; se persistir, avise o usuario.";

    public static bool IsKnown(Exception ex) => ex is KeyNotFoundException
        or PlanFeatureUnavailableException
        or InvalidOperationException
        or ArgumentException
        or PowerBIApiException
        or AgentTestFailedException;

    public static string ToMessage(Exception ex, string functionName) => ex switch
    {
        // Feature 027: sem saldo ou sem modelos da AvaBot, a mesma frase de todos os canais.
        _ when AiServiceUnavailable.Is(ex) => AiServiceUnavailable.Message,
        // Feature 028: a mesma mensagem do painel e da API.
        PlanFeatureUnavailableException => ex.Message,
        KeyNotFoundException or InvalidOperationException or ArgumentException or PowerBIApiException
            or AgentTestFailedException => ex.Message,
        _ => InternalErrorMessage(functionName)
    };
}
