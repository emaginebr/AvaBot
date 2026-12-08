using AvaBot.DTO;

namespace AvaBot.Application.Services.AgentFunctions.Functions;

/// <summary>
/// Telegram e WhatsApp (antes ChannelTools). Nenhuma funcao le ou grava token, regenera o segredo do
/// webhook, pareia QR code ou desconecta: isso continua no painel.
/// </summary>
public static class ChannelFunctions
{
    /// <summary>Status devolvido quando o usuario ainda nao pareou o WhatsApp no painel.</summary>
    public const string NotStartedStatus = "NOT_STARTED";

    public static string MissingTokenMessage(string agentName) =>
        $"Este agente nao tem bot do Telegram configurado. Peca ao usuario para informar o token no painel, em Agentes > {agentName} > Telegram.";

    public static IEnumerable<IAgentFunction> All()
    {
        yield return new AgentFunction
        {
            Name = "obter_telegram",
            Title = "Situacao do Telegram",
            Description = "Situacao do bot do Telegram do agente: nome do bot, se o token foi configurado pelo usuario e se o webhook esta registrado (com a URL). Nunca devolve o token nem o segredo do webhook.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.Telegram,
            Handler = async (ctx, _, _) =>
            {
                var agent = ctx.Agent;

                // Sem token nao ha o que perguntar ao Telegram.
                if (string.IsNullOrEmpty(agent.TelegramBotToken))
                    return new TelegramMcpInfo { BotName = agent.TelegramBotName, BotConfigured = false, WebhookRegistered = false };

                var info = await ctx.Get<TelegramService>().GetWebhookInfoAsync(ctx.AgentId, ctx.ActingUserId);
                return new TelegramMcpInfo
                {
                    BotName = agent.TelegramBotName,
                    BotConfigured = true,
                    WebhookRegistered = !string.IsNullOrEmpty(info.WebhookUrl),
                    WebhookUrl = string.IsNullOrEmpty(info.WebhookUrl) ? null : info.WebhookUrl
                };
            }
        };

        yield return new AgentFunction
        {
            Name = "registrar_webhook_telegram",
            Title = "Registrar o webhook do Telegram",
            Description = "Registra (ou re-registra) o webhook do bot do Telegram do agente no endereco publico do AvaBot, usando o token ja informado pelo usuario. Nao existe funcao para informar o token nem para regenerar o segredo do webhook.",
            Idempotent = true,
            RequiredFeature = PlanFeature.Telegram,
            Handler = async (ctx, _, _) =>
            {
                var agent = ctx.Agent;
                if (string.IsNullOrEmpty(agent.TelegramBotToken))
                    throw new InvalidOperationException(MissingTokenMessage(agent.Name));

                var info = await ctx.Get<TelegramService>().SetupWebhookAsync(ctx.AgentId, ctx.ActingUserId);
                return new TelegramMcpInfo
                {
                    BotName = agent.TelegramBotName,
                    BotConfigured = true,
                    WebhookRegistered = info.IsConfigured,
                    WebhookUrl = info.WebhookUrl
                };
            }
        };

        yield return new AgentFunction
        {
            Name = "obter_whatsapp",
            Title = "Situacao do WhatsApp",
            Description = "Situacao da conexao do WhatsApp do agente (status do WPP Connect e se esta conectado). O pareamento por QR code e a desconexao continuam sendo feitos pelo usuario no painel.",
            ReadOnly = true,
            Idempotent = true,
            RequiredFeature = PlanFeature.Whatsapp,
            Handler = async (ctx, _, _) =>
            {
                var agent = ctx.Agent;

                // Sem sessao iniciada no painel nao ha o que consultar no WPP Connect.
                if (string.IsNullOrEmpty(agent.WhatsappToken))
                    return new WhatsappMcpInfo { Status = NotStartedStatus, IsConnected = false };

                try
                {
                    var status = await ctx.Get<WhatsappService>().GetStatusAsync(agent.Slug, ctx.ActingUserId);
                    return new WhatsappMcpInfo { Status = status.Status, IsConnected = status.IsConnected };
                }
                catch (Exception ex) when (ex is not KeyNotFoundException and not OperationCanceledException)
                {
                    throw new InvalidOperationException($"Nao foi possivel consultar o WhatsApp: {ex.Message}");
                }
            }
        };
    }
}
