using AvaBot.Application.Services.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Context;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Repository;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.AiUsage;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Plans;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Application.Services.Payments;

namespace AvaBot.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAvaBotServices(this IServiceCollection services, IConfiguration configuration)
    {
        // DbContext
        services.AddDbContext<AvaBotContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("AvaBotContext")));

        // Repositories
        services.AddScoped<IAgentRepository<Agent>, AgentRepository>();
        services.AddScoped<IAgentMemberRepository<AgentMember>, AgentMemberRepository>();
        services.AddScoped<IAgentInviteRepository<AgentInvite>, AgentInviteRepository>();
        services.AddScoped<IKnowledgeFileRepository<KnowledgeFile>, KnowledgeFileRepository>();
        services.AddScoped<IChatSessionRepository<ChatSession>, ChatSessionRepository>();
        services.AddScoped<IChatMessageRepository<ChatMessage>, ChatMessageRepository>();
        services.AddScoped<ITelegramChatRepository<TelegramChat>, TelegramChatRepository>();
        services.AddScoped<IAgentPowerBIConfigRepository<AgentPowerBIConfig>, AgentPowerBIConfigRepository>();
        services.AddScoped<IPowerBIDatasetRepository<PowerBIDataset>, PowerBIDatasetRepository>();
        services.AddScoped<IPowerBIQueryLogRepository<PowerBIQueryLog>, PowerBIQueryLogRepository>();
        services.AddScoped<IUserRepository<User>, UserRepository>();
        services.AddScoped<IAgentMcpTokenRepository<AgentMcpToken>, AgentMcpTokenRepository>();
        services.AddScoped<IAgentFunctionLogRepository<AgentFunctionLog>, AgentFunctionLogRepository>();
        services.AddScoped<IWhatsappContactRepository<WhatsappContact>, WhatsappContactRepository>();
        services.AddScoped<IWhatsappAccessRequestRepository<WhatsappAccessRequest>, WhatsappAccessRequestRepository>();
        services.AddScoped<IWhatsappSenderStateRepository<WhatsappSenderState>, WhatsappSenderStateRepository>();
        services.AddScoped<IKnowledgeChunkRepository, KnowledgeChunkRepository>();
        // Feature 040: consumo publico do dia (teto diario) e bloqueios das conversas.
        services.AddScoped<IAgentDailyUsageRepository, AgentDailyUsageRepository>();
        services.AddScoped<IChatBlockRepository, ChatBlockRepository>();
        services.AddScoped<IAgentSecurityChangeRepository<AgentSecurityChange>, AgentSecurityChangeRepository>();
        services.AddScoped<IPasswordResetRepository<PasswordReset>, PasswordResetRepository>();
        // Feature 036: codigos de confirmacao do e-mail (so o hash).
        services.AddScoped<IEmailVerificationCodeRepository<EmailVerificationCode>, EmailVerificationCodeRepository>();
        services.AddScoped<IAiUsageRepository<AiUsageRecord>, AiUsageRepository>();
        services.AddScoped<IAgentTokenBalanceRepository<AgentTokenBalance>, AgentTokenBalanceRepository>();
        services.AddScoped<IAgentPlanChangeRepository<AgentPlanChange>, AgentPlanChangeRepository>();
        services.AddScoped<IAgentTokenPackRepository<AgentTokenPack>, AgentTokenPackRepository>();
        services.AddScoped<IAgentImageRepository<AgentImage>, AgentImageRepository>();
        services.AddScoped<IAgentPurchaseRepository<AgentPurchase>, AgentPurchaseRepository>();
        // Feature 034: cartao salvo da conta (token do Asaas cifrado).
        services.AddScoped<IUserSavedCardRepository<UserSavedCard>, UserSavedCardRepository>();
        // Feature 031 (research R6): transacao compartilhada pelos repositorios do escopo.
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        // Feature 032: assinaturas e avisos do Asaas.
        services.AddScoped<IAgentSubscriptionRepository<AgentSubscription>, AgentSubscriptionRepository>();
        services.AddScoped<IPaymentEventRepository, PaymentEventRepository>();
        // Feature 033: lotes de tokens com validade.
        services.AddScoped<IAgentTokenLotRepository<AgentTokenLot>, AgentTokenLotRepository>();

        // Planos dos agentes (feature 028): catalogo validado na subida; regras num servico so.
        services.AddOptions<PlansSettings>()
            .Bind(configuration.GetSection(PlansSettings.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PlansSettings>, PlansSettingsValidator>();
        services.AddSingleton<IAgentPlanPolicy, AgentPlanPolicy>();
        services.AddScoped<AgentPlanService>();
        services.AddScoped<TokenPackService>();
        // Feature 033: lotes de tokens (periodo do plano e pacotes) e conta congelada.
        services.AddScoped<ITokenLotService, TokenLotService>();
        services.AddScoped<IAgentFreezeService, AgentFreezeService>();
        // Feature 035: cotacao da troca de plano (tipo, credito proporcional e efeito) da previa e do checkout.
        services.AddScoped<IPlanChangeQuoteService, PlanChangeQuoteService>();
        // Feature 031: historico de compras (trocas de plano e tokens avulsos).
        services.AddScoped<AgentPurchaseService>();
        // Pagamentos pelo Asaas (feature 032, skill dotnet-asaas). Sem Asaas:ApiKey o pagamento fica desligado e a
        // API sobe; com a chave, a configuracao e validada na subida (ambiente x chave, webhook, HTTPS).
        services.AddOptions<AsaasSettings>()
            .Bind(configuration.GetSection(AsaasSettings.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AsaasSettings>, AsaasSettingsValidator>();
        // Feature 033: periodo do plano e validade dos tokens validados na subida.
        services.AddOptions<PaymentsSettings>()
            .Bind(configuration.GetSection(PaymentsSettings.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PaymentsSettings>, PaymentsSettingsValidator>();
        services.AddHttpClient(AsaasAppService.HTTP_CLIENT_NAME, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<AsaasSettings>>().Value;
            client.BaseAddress = new Uri(settings.ResolveApiUrl());
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds > 0 ? settings.TimeoutSeconds : 30);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(string.IsNullOrWhiteSpace(settings.UserAgent) ? "AvaBot" : settings.UserAgent.Trim());
        });
        // Feature 038: download do PDF do boleto em cliente proprio, sem redirecionamento automatico. O
        // AsaasAppService segue os 3xx a mao e valida cada destino antes de requisitar (protecao contra SSRF).
        services.AddHttpClient(AsaasAppService.BANK_SLIP_HTTP_CLIENT_NAME, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<AsaasSettings>>().Value;
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds > 0 ? settings.TimeoutSeconds : 30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(string.IsNullOrWhiteSpace(settings.UserAgent) ? "AvaBot" : settings.UserAgent.Trim());
        })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddScoped<IAsaasAppService, AsaasAppService>();
        services.AddSingleton<TokenPricing>();
        // Assinaturas (T038-T044): o SubscriptionService atende o PaymentApplyService/webhook (hook) e a troca de plano
        // (IPlanSubscriptions), na mesma instancia do escopo.
        services.AddScoped<SubscriptionService>();
        services.AddScoped<ISubscriptionPaymentHook>(sp => sp.GetRequiredService<SubscriptionService>());
        services.AddScoped<IPlanSubscriptions>(sp => sp.GetRequiredService<SubscriptionService>());
        // Feature 035 (research R5): renovacao com downgrade paga antes do vencimento, aplicada em apply_at pela
        // conciliacao e, de forma preguicosa, pelo AgentFreezeService.
        services.AddScoped<IScheduledRenewalApplier>(sp => sp.GetRequiredService<SubscriptionService>());
        services.AddScoped<SubscriptionCheckoutService>();
        services.AddScoped<PaymentCustomerService>();
        services.AddScoped<SavedCardService>();
        services.AddScoped<PaymentCheckoutFactory>();
        services.AddScoped<PaymentApplyService>();
        services.AddScoped<PaymentWebhookService>();
        services.AddScoped<PaymentQueryService>();
        // Feature 038: PDF do boleto entregue pela API (o navegador nao acessa o provedor).
        services.AddScoped<BoletoDownloadService>();
        services.AddScoped<TokenCheckoutService>();

        // Feature 030: catalogo das imagens prontas; carrega os recursos aqui, na subida.
        services.AddSingleton(AgentImagePresetCatalog.Default);
        services.AddScoped<AgentImageService>();

        // Domain Services
        services.AddScoped<IEmailVerificationService, EmailVerificationService>();
        services.AddScoped<UserService>();
        services.AddScoped<SessionQueryService>();
        services.AddScoped<AiUsageQueryService>();
        services.AddScoped<KnowledgeFileService>();
        services.AddScoped<AgentService>();
        services.AddScoped<AgentMemberService>();
        services.AddScoped<AgentInviteService>();
        services.AddScoped<IngestionService>();
        services.AddScoped<SearchService>();
        // Feature 040: protecao das conversas (limites em memoria, teto diario, avisos ao dono).
        services.Configure<ChatLimitsSettings>(configuration.GetSection(ChatLimitsSettings.SectionName));
        services.AddSingleton<ChatRateLimiter>();
        services.AddSingleton<AgentChatLimits>();
        services.AddScoped<DailyCapService>();
        services.AddScoped<ChatBlockService>();
        services.AddScoped<ChatAlertService>();
        services.AddScoped<ChatGuard>();
        services.AddScoped<ChatProtectionService>();
        services.AddScoped<ChatService>();
        services.AddScoped<TelegramService>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<WhatsappAccessService>();
        services.AddScoped<WhatsappService>();
        services.AddScoped<PowerBIService>();
        services.AddScoped<PowerBISchemaBuilder>();
        services.AddScoped<PowerBIToolProvider>();

        // MCP por agente (feature 029): catalogo unico de funcoes (sem dependencias), runner, tokens e chat do painel.
        services.AddSingleton(AgentFunctionCatalog.Default);
        services.AddSingleton<AgentFunctionConfirmations>();
        services.AddScoped<AgentFunctionRunner>();
        services.AddScoped<AgentFunctionToolProvider>();
        services.AddScoped<AgentMcpTokenService>();

        // WPP Connect HttpClient
        services.AddHttpClient("WppConnect", (sp, client) =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            client.BaseAddress = new Uri(config["WppConnect:BaseUrl"] ?? "http://localhost:21465");
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        });
        services.AddScoped<IWppConnectService, WppConnectService>();

        // Power BI HttpClient
        services.AddHttpClient("PowerBI", client =>
        {
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        });
        services.AddHttpClient("EntraId", client =>
        {
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        });

        // Usado pelo diagnostico de chave (GET /models): sem Body/credencial padrao.
        services.AddHttpClient("OpenAI", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        // Emails transacionais (feature 025, skill dotnet-mailersend). Token vazio: envio desligado.
        services.Configure<MailerSendSettings>(configuration.GetSection(MailerSendSettings.SectionName));
        services.AddHttpClient(MailerSendAppService.HTTP_CLIENT_NAME, (sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<MailerSendSettings>>().Value;
            var apiUrl = string.IsNullOrWhiteSpace(settings.ApiUrl) ? MailerSendSettings.DEFAULT_API_URL : settings.ApiUrl.Trim();
            client.BaseAddress = new Uri(apiUrl.EndsWith('/') ? apiUrl : apiUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds > 0 ? settings.TimeoutSeconds : 10);
        });
        services.AddScoped<IMailerSendAppService, MailerSendAppService>();
        services.AddSingleton<EmailLinkBuilder>();
        services.AddSingleton<EmailTemplateRenderer>();
        services.AddSingleton(sp => new EmailQueue(sp.GetRequiredService<ILogger<EmailQueue>>()));
        services.AddScoped<EmailDispatcher>();
        services.AddScoped<IEmailNotificationService, EmailNotificationService>();
        services.AddHostedService<EmailDispatchBackgroundService>();

        services.AddMemoryCache();
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IPowerBIClient, PowerBIClient>();

        // Consumo de tokens (feature 026): a conversa so enfileira; a gravacao e em lote, em segundo plano.
        services.AddSingleton(sp => new AiUsageQueue(sp.GetRequiredService<ILogger<AiUsageQueue>>()));
        services.AddSingleton<IAiUsageRecorder<AiUsageRecord>>(sp => sp.GetRequiredService<AiUsageQueue>());
        services.AddHostedService<AiUsageWriterBackgroundService>();

        services.AddHostedService<PowerBIQueryLogCleanupService>();
        services.AddHostedService<AgentFunctionLogCleanupService>();
        // Feature 032 (T044): conciliacao dos pagamentos e rotina diaria das assinaturas.
        services.AddHostedService<PaymentReconciliationService>();
        // Feature 021: reprocessa na subida os arquivos prontos que ainda nao tem trechos no banco.
        services.AddHostedService<KnowledgeChunkBackfillService>();

        // AutoMapper
        services.AddSingleton<AutoMapper.IMapper>(sp =>
        {
            var expression = new AutoMapper.MapperConfigurationExpression();
            expression.AddMaps(typeof(AgentProfile).Assembly);
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var config = new AutoMapper.MapperConfiguration(expression, loggerFactory);
            return config.CreateMapper();
        });

        // App Services
        // Scoped: resolve a credencial do agente via repositorio (DbContext scoped),
        // entao nao pode ser singleton capturando uma dependencia de escopo menor.
        // Feature 027: roteador de IA (modelos da AvaBot ou proprios) com dois adaptadores de protocolo.
        services.Configure<AiModelsSettings>(configuration.GetSection(AiModelsSettings.SectionName));
        services.Configure<AvaBotModelsSettings>(configuration.GetSection(AvaBotModelsSettings.SectionName));
        services.AddSingleton<IAiProtocolClient, OpenAICompatibleClient>();
        services.AddSingleton<IAiProtocolClient, AnthropicCompatibleClient>();
        services.AddScoped<IAiConnectionResolver, AiConnectionResolver>();
        services.AddScoped<ITokenQuotaService, TokenQuotaService>();
        services.AddScoped<AgentAiConfigService>();
        services.AddScoped<IAiService, AiService>();

        return services;
    }
}
