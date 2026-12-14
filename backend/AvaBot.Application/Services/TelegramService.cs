using AvaBot.Application.Services.Chat;
using AvaBot.Infra.Interfaces.AppServices;
using System.Security.Cryptography;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace AvaBot.Application.Services;

public class TelegramService
{
    /// <summary>Endereço padrão (produção) quando Telegram:WebhookBaseUrl não está configurado.</summary>
    public const string DefaultWebhookBaseUrl = "https://avabot.net/api/telegram";

    private readonly ITelegramChatRepository<TelegramChat> _telegramChatRepo;
    private readonly IChatSessionRepository<ChatSession> _sessionRepo;
    private readonly IAgentRepository<Agent> _agentRepo;
    private readonly ChatService _chatService;
    private readonly AgentService _agentService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<TelegramService> _logger;
    private readonly IAgentPlanPolicy _planPolicy;
    // Feature 033: conta congelada (plano pago vencido). Nulo so nos testes antigos.
    private readonly IAgentFreezeService? _freeze;

    public TelegramService(
        ITelegramChatRepository<TelegramChat> telegramChatRepo,
        IChatSessionRepository<ChatSession> sessionRepo,
        IAgentRepository<Agent> agentRepo,
        ChatService chatService,
        AgentService agentService,
        IConfiguration configuration,
        ILogger<TelegramService> logger,
        IAgentPlanPolicy planPolicy,
        IAgentFreezeService? freeze = null)
    {
        _planPolicy = planPolicy;
        _freeze = freeze;
        _telegramChatRepo = telegramChatRepo;
        _sessionRepo = sessionRepo;
        _agentRepo = agentRepo;
        _chatService = chatService;
        _agentService = agentService;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task ProcessUpdateAsync(Agent agent, Update update)
    {
        // Feature 028: fora do plano o bot nao responde; a configuracao fica guardada (FR-010, FR-014).
        if (!_planPolicy.Has(agent, DTO.PlanFeature.Telegram))
        {
            _logger.LogInformation("Mensagem do Telegram ignorada: o plano do agente {AgentId} nao inclui o Telegram.", agent.AgentId);
            return;
        }

        // Feature 033 (research R4): conta congelada, o bot nao responde (o webhook devolve 200 sem processar).
        if (_freeze != null && (await _freeze.GetAsync(agent)).Frozen)
        {
            _logger.LogInformation("Mensagem do Telegram ignorada: o plano do agente {AgentId} venceu (conta congelada).", agent.AgentId);
            return;
        }

        var botClient = CreateBotClient(agent.TelegramBotToken!);

        if (update.Message is not { } message)
            return;

        if (message.Text is not null && message.Text.StartsWith("/start"))
        {
            await HandleStartCommandAsync(agent, botClient, message);
            return;
        }

        if (message.Text is null)
        {
            await SendMessageAsync(botClient, message.Chat.Id, "Desculpe, eu so consigo processar mensagens de texto.");
            return;
        }

        await HandleTextMessageAsync(agent, botClient, message);
    }

    private async Task HandleStartCommandAsync(Agent agent, ITelegramBotClient botClient, Message message)
    {
        try
        {
            var session = await _chatService.CreateSessionAsync(
                agent.AgentId,
                message.From?.FirstName,
                null,
                null,
                AiUsageChannel.Telegram);

            var existingChat = await _telegramChatRepo.GetByChatIdAsync(message.Chat.Id);
            if (existingChat != null)
            {
                existingChat.ChatSessionId = session.ChatSessionId;
                existingChat.TelegramUsername = message.From?.Username;
                existingChat.TelegramFirstName = message.From?.FirstName;
                await _telegramChatRepo.UpdateAsync(existingChat);
            }
            else
            {
                var telegramChat = new TelegramChat
                {
                    TelegramChatId = message.Chat.Id,
                    AgentId = agent.AgentId,
                    ChatSessionId = session.ChatSessionId,
                    TelegramUsername = message.From?.Username,
                    TelegramFirstName = message.From?.FirstName
                };
                await _telegramChatRepo.CreateAsync(telegramChat);
            }

            var welcomeMessage = $"Ola{(message.From?.FirstName != null ? $", {message.From.FirstName}" : "")}! "
                + $"Eu sou o assistente {agent.Name}. Como posso ajudar voce hoje?";
            await SendMessageAsync(botClient, message.Chat.Id, welcomeMessage);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao processar /start para chat {ChatId}", message.Chat.Id);
            await SendMessageAsync(botClient, message.Chat.Id, "Ocorreu um erro. Por favor, tente novamente com /start.");
        }
    }

    private async Task HandleTextMessageAsync(Agent agent, ITelegramBotClient botClient, Message message)
    {
        try
        {
            var telegramChat = await _telegramChatRepo.GetByChatIdAsync(message.Chat.Id);
            if (telegramChat == null)
            {
                await SendMessageAsync(botClient, message.Chat.Id, "Por favor, envie /start para iniciar uma conversa.");
                return;
            }

            if (agent.Status == 0)
            {
                await SendMessageAsync(botClient, message.Chat.Id, "O agente esta temporariamente indisponivel. Tente novamente mais tarde.");
                return;
            }

            var fullResponse = string.Empty;
            await foreach (var token in _chatService.ProcessMessageAsync(
                agent.AgentId,
                telegramChat.ChatSessionId,
                agent.SystemPrompt,
                message.Text!,
                AiUsageChannel.Telegram,
                contactKey: message.Chat.Id.ToString()))
            {
                fullResponse += token;
            }

            await SendMessageAsync(botClient, message.Chat.Id, fullResponse);
        }
        catch (ChatRefusedException refused)
        {
            // Feature 040: recusa antes da IA; o aviso de ritmo sai no maximo uma vez por minuto ao mesmo chat.
            if (refused.Notify)
                await SendMessageAsync(botClient, message.Chat.Id, refused.UserMessage);
        }
        catch (Exception ex) when (AiServiceUnavailable.Is(ex))
        {
            // Feature 027: sem saldo ou sem modelos configurados, a mesma frase de todos os canais.
            _logger.LogWarning("IA indisponivel para o agente {AgentId} no Telegram: {Reason}", agent.AgentId, AiServiceUnavailable.ErrorCode(ex));
            await SendMessageAsync(botClient, message.Chat.Id, AiServiceUnavailable.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao processar mensagem do Telegram para chat {ChatId}", message.Chat.Id);
            await SendMessageAsync(botClient, message.Chat.Id, "Desculpe, ocorreu um erro ao processar sua mensagem. Tente novamente.");
        }
    }

    private static async Task SendMessageAsync(ITelegramBotClient botClient, long chatId, string text)
    {
        try
        {
            await botClient.SendMessage(chatId, text, parseMode: ParseMode.Markdown);
        }
        catch (Exception)
        {
            await botClient.SendMessage(chatId, text);
        }
    }

    /// <summary>
    /// URL do webhook do agente no ambiente atual (Telegram:WebhookBaseUrl; feature 024). Em
    /// homologação aponta para homolog.avabot.net, para não registrar o bot em produção.
    /// </summary>
    public static string BuildWebhookUrl(IConfiguration configuration, string slug)
    {
        var configured = configuration["Telegram:WebhookBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configured) ? DefaultWebhookBaseUrl : configured;
        return $"{baseUrl.TrimEnd('/')}/{slug}/webhook";
    }

    public async Task<TelegramWebhookInfo> SetupWebhookAsync(long agentId, long userId)
    {
        var agent = await _agentRepo.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        _planPolicy.Ensure(agent, DTO.PlanFeature.Telegram);

        if (string.IsNullOrEmpty(agent.TelegramBotToken))
            throw new InvalidOperationException("Agente nao possui TelegramBotToken configurado");

        var botClient = CreateBotClient(agent.TelegramBotToken);
        var webhookUrl = BuildWebhookUrl(_configuration, agent.Slug);

        await botClient.SetWebhook(
            url: webhookUrl,
            secretToken: agent.TelegramWebhookSecret,
            allowedUpdates: [UpdateType.Message]);

        _logger.LogInformation("Webhook registrado para agente {AgentId} em {Url}", agentId, webhookUrl);

        return new TelegramWebhookInfo
        {
            AgentId = agent.AgentId,
            AgentSlug = agent.Slug,
            WebhookUrl = webhookUrl,
            IsConfigured = true
        };
    }

    public async Task<TelegramWebhookInfo> GetWebhookInfoAsync(long agentId, long userId)
    {
        var agent = await _agentRepo.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        _planPolicy.Ensure(agent, DTO.PlanFeature.Telegram);

        if (string.IsNullOrEmpty(agent.TelegramBotToken))
            throw new InvalidOperationException("Agente nao possui TelegramBotToken configurado");

        var botClient = CreateBotClient(agent.TelegramBotToken);
        var webhookInfo = await botClient.GetWebhookInfo();

        return new TelegramWebhookInfo
        {
            AgentId = agent.AgentId,
            AgentSlug = agent.Slug,
            WebhookUrl = webhookInfo.Url,
            IsConfigured = !string.IsNullOrEmpty(webhookInfo.Url)
        };
    }

    public async Task<TelegramWebhookInfo> RegenerateWebhookSecretAsync(long agentId, long userId)
    {
        var agent = await _agentRepo.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        _planPolicy.Ensure(agent, DTO.PlanFeature.Telegram);

        if (string.IsNullOrEmpty(agent.TelegramBotToken))
            throw new InvalidOperationException("Agente nao possui TelegramBotToken configurado");

        agent.TelegramWebhookSecret = GenerateWebhookSecret();
        await _agentRepo.UpdateAsync(agent);

        return await SetupWebhookAsync(agentId, userId);
    }

    public static string GenerateWebhookSecret()
    {
        return RandomNumberGenerator.GetHexString(32);
    }

    private static ITelegramBotClient CreateBotClient(string botToken)
    {
        return new TelegramBotClient(botToken);
    }
}
