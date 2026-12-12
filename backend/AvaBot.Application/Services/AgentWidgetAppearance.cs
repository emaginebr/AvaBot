using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Application.Services;

/// <summary>
/// Aparencia do widget do agente (feature 039): padroes, resolucao para a rota publica e gravacao a partir
/// do <see cref="AgentInsertInfo"/>. Sem regra de plano: cor, estilo, fechar e mensagem valem em todos os planos.
/// </summary>
public static class AgentWidgetAppearance
{
    public const string DefaultColor = "#3668fc";
    public const string DefaultGreeting = "Olá! Como posso ajudar?";
    public const int MaxGreetingLength = 120;

    /// <summary>Cor efetiva: a gravada ou, se nula/vazia, a padrao.</summary>
    public static string ResolveColor(string? color) =>
        string.IsNullOrWhiteSpace(color) ? DefaultColor : color;

    /// <summary>Mensagem efetiva do balao: a gravada ou, se nula/vazia, a padrao.</summary>
    public static string ResolveGreeting(string? greeting) =>
        string.IsNullOrWhiteSpace(greeting) ? DefaultGreeting : greeting;

    /// <summary>Chave publica do estilo do avatar: large | small | round.</summary>
    public static string ToStyleKey(AgentWidgetAvatarStyle style) => style switch
    {
        AgentWidgetAvatarStyle.Small => "small",
        AgentWidgetAvatarStyle.Round => "round",
        _ => "large"
    };

    /// <summary>
    /// Aplica os campos de aparencia informados. Campo nulo (ausente no corpo) mantem o valor atual;
    /// cor/mensagem vazias ou so com espacos voltam ao padrao (nulo). Cor em minusculas; mensagem com Trim.
    /// A validacao (formato, faixa e tamanho) e feita antes, no AgentInsertInfoValidator.
    /// </summary>
    public static void Apply(Agent agent, AgentInsertInfo info)
    {
        if (info.WidgetColor != null)
            agent.WidgetColor = string.IsNullOrWhiteSpace(info.WidgetColor)
                ? null
                : info.WidgetColor.Trim().ToLowerInvariant();

        if (info.WidgetAvatarStyle.HasValue)
            agent.WidgetAvatarStyle = (AgentWidgetAvatarStyle)info.WidgetAvatarStyle.Value;

        if (info.WidgetAllowClose.HasValue)
            agent.WidgetAllowClose = info.WidgetAllowClose.Value;

        if (info.WidgetGreeting != null)
            agent.WidgetGreeting = string.IsNullOrWhiteSpace(info.WidgetGreeting)
                ? null
                : info.WidgetGreeting.Trim();
    }
}
