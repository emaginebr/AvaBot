using AvaBot.Domain.Enums;
using AvaBot.DTO;

namespace AvaBot.Domain.Models;

public class Agent
{
    public long AgentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string SystemPrompt { get; set; } = string.Empty;
    public string ChatModel { get; set; } = string.Empty;
    // Feature 027: chave do provedor de IA nos modelos proprios (antes so OpenAI), cifrada.
    public string? AiApiKeyEncrypted { get; set; }
    public AiMode AiMode { get; set; } = AiMode.AvaBot;
    public AiProvider? AiProvider { get; set; }
    public AiApiFormat? AiApiFormat { get; set; }
    public string? AiBaseUrl { get; set; }
    public int Status { get; set; } = 1;
    public bool CollectName { get; set; }
    public bool CollectEmail { get; set; }
    public bool CollectPhone { get; set; }
    public string? TelegramBotName { get; set; }
    public string? TelegramBotToken { get; set; }
    public string? TelegramWebhookSecret { get; set; }
    public string? WhatsappToken { get; set; }
    // Controle de acesso do WhatsApp (feature 018). Frases nulas usam o texto padrao.
    public WhatsappAccessMode WhatsappAccessMode { get; set; } = WhatsappAccessMode.All;
    public string? WhatsappOfferMessage { get; set; }
    public string? WhatsappConfirmationMessage { get; set; }
    public string? WhatsappWaitingMessage { get; set; }
    public string? WhatsappDeclinedMessage { get; set; }
    public bool PowerBIEnabled { get; set; }
    // Dono do agente: so ele suspende/reativa e remove membros (feature 023); sempre e membro.
    // Nulo so entre a migracao de schema e o bootstrap da conta do administrador (feature 016).
    public long? OwnerUserId { get; set; }
    // Feature 028: plano do agente (chave do catalogo Plans), ciclo e datas. O padrao "max" so vale
    // para objetos montados em memoria: a criacao sempre grava o plano escolhido e a migracao pos
    // os agentes existentes no Max (research R9).
    public string PlanKey { get; set; } = PlanKeys.Max;
    public BillingCycle BillingCycle { get; set; } = BillingCycle.Monthly;
    public DateTime PlanStartedAt { get; set; }
    public DateTime PlanRenewsAt { get; set; }
    /// <summary>
    /// Feature 030: chave da imagem pronta escolhida (catalogo AgentImagePresetCatalog), inclusive de
    /// personagem retirada. Nula = sem imagem pronta. Nunca coexiste com a imagem propria (AgentImage).
    /// </summary>
    public string? ImagePreset { get; set; }
    // Feature 039: aparencia do widget. Nulo em cor/mensagem = padrao (AgentWidgetAppearance).
    public string? WidgetColor { get; set; }
    public AgentWidgetAvatarStyle WidgetAvatarStyle { get; set; } = AgentWidgetAvatarStyle.Large;
    public bool WidgetAllowClose { get; set; }
    public string? WidgetGreeting { get; set; }
    /// <summary>
    /// Feature 040: teto diario do canal publico, em % da cota mensal de tokens do plano (1 a 100). Nulo = padrao
    /// (ChatLimits:DefaultDailyCapPercent). Nao ha como desligar o teto.
    /// </summary>
    public short? DailyPublicCapPercent { get; set; }
    /// <summary>Feature 040: segredo do webhook do WhatsApp, gerado ao registrar o webhook. Nunca sai em DTO, log ou MCP.</summary>
    public string? WhatsappWebhookSecret { get; set; }

    // Feature 041: limites do atendimento por agente; nulo = padrao de ChatLimits.
    public short? QuestionsPerMinute { get; set; }
    public short? QuestionsPerSession { get; set; }
    public short? SessionsPerHourPerOrigin { get; set; }
    public short? ConnectionsPerOrigin { get; set; }
    public short? MessagesPerMinutePerContact { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public User? Owner { get; set; }
    public ICollection<AgentMember> Members { get; set; } = new List<AgentMember>();
    public ICollection<KnowledgeFile> KnowledgeFiles { get; set; } = new List<KnowledgeFile>();
    public ICollection<ChatSession> ChatSessions { get; set; } = new List<ChatSession>();
    public ICollection<PowerBIDataset> PowerBIDatasets { get; set; } = new List<PowerBIDataset>();
    public AgentPowerBIConfig? PowerBIConfig { get; set; }
    public ICollection<AgentTokenBalance> TokenBalances { get; set; } = new List<AgentTokenBalance>();
    public ICollection<WhatsappContact> WhatsappContacts { get; set; } = new List<WhatsappContact>();
    public ICollection<WhatsappAccessRequest> WhatsappAccessRequests { get; set; } = new List<WhatsappAccessRequest>();
    public AgentImage? Image { get; set; }
    public ICollection<AgentPlanChange> PlanChanges { get; set; } = new List<AgentPlanChange>();
    public ICollection<AgentTokenPack> TokenPacks { get; set; } = new List<AgentTokenPack>();
    // Feature 033: lotes de tokens com validade (substituem o saldo avulso extra_token_balance).
    public ICollection<AgentTokenLot> TokenLots { get; set; } = new List<AgentTokenLot>();

    /// <summary>
    /// Data de renovacao do plano sem periodo pago (Gratuito e criacao do agente): um mes ou um ano apos o inicio.
    /// Feature 033: o plano pago segue o periodo de 30 dias (PlanPeriod), calculado na confirmacao do pagamento.
    /// </summary>
    public static DateTime RenewalFor(DateTime startedAt, BillingCycle cycle) =>
        cycle == BillingCycle.Annual ? startedAt.AddYears(1) : startedAt.AddMonths(1);

    /// <summary>Texto efetivo da frase pronta: o personalizado ou, se nulo, o padrao.</summary>
    public string GetWhatsappMessage(WhatsappAccessMessage kind) => kind switch
    {
        WhatsappAccessMessage.Offer => WhatsappOfferMessage ?? WhatsappAccessDefaults.OfferMessage,
        WhatsappAccessMessage.Confirmation => WhatsappConfirmationMessage ?? WhatsappAccessDefaults.ConfirmationMessage,
        WhatsappAccessMessage.Waiting => WhatsappWaitingMessage ?? WhatsappAccessDefaults.WaitingMessage,
        WhatsappAccessMessage.Declined => WhatsappDeclinedMessage ?? WhatsappAccessDefaults.DeclinedMessage,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string GetDefaultWhatsappMessage(WhatsappAccessMessage kind) => kind switch
    {
        WhatsappAccessMessage.Offer => WhatsappAccessDefaults.OfferMessage,
        WhatsappAccessMessage.Confirmation => WhatsappAccessDefaults.ConfirmationMessage,
        WhatsappAccessMessage.Waiting => WhatsappAccessDefaults.WaitingMessage,
        WhatsappAccessMessage.Declined => WhatsappAccessDefaults.DeclinedMessage,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
