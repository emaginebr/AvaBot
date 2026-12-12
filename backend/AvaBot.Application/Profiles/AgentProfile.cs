using AutoMapper;
using AvaBot.Application.Services;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Application.Profiles;

public class AgentProfile : Profile
{
    public AgentProfile()
    {
        // A credencial e derivada: so o indicador de presenca sai para o cliente.
        CreateMap<Agent, AgentInfo>()
            // Feature 027: no modo AvaBot, provedor e modelo do sistema sao preenchidos por
            // AgentAiConfigService.ApplyEffective (dependem da configuracao do ambiente).
            .ForMember(d => d.AiMode, opt => opt.MapFrom(s => s.AiMode == AiMode.Own ? "own" : "avabot"))
            .ForMember(d => d.AiProvider, opt => opt.MapFrom(s => s.AiMode == AiMode.Own && s.AiProvider != null ? AiProviderNames.ToKey(s.AiProvider.Value) : null))
            .ForMember(d => d.AiModel, opt => opt.MapFrom(s => s.AiMode == AiMode.Own ? s.ChatModel : null))
            // Papel depende de quem pede: o controller preenche IsOwner (feature 023).
            .ForMember(d => d.IsOwner, opt => opt.Ignore())
            .ForMember(d => d.OwnerName, opt => opt.MapFrom(s => s.Owner != null ? s.Owner.Name : null))
            // Feature 028: plano, nome exibido, imagem e recursos dependem do catalogo e da imagem:
            // preenchidos por IAgentPlanPolicy.Apply e AgentImageService.
            .ForMember(d => d.PlanKey, opt => opt.Ignore())
            .ForMember(d => d.PlanName, opt => opt.Ignore())
            .ForMember(d => d.BillingCycle, opt => opt.Ignore())
            .ForMember(d => d.DisplayName, opt => opt.Ignore())
            .ForMember(d => d.ImageUrl, opt => opt.Ignore())
            .ForMember(d => d.Features, opt => opt.Ignore())
            // Feature 030: chave da imagem pronta escolhida (so no painel; nunca no AgentChatConfigInfo).
            .ForMember(d => d.ImagePreset, opt => opt.MapFrom(s => s.ImagePreset))
            // Feature 039: aparencia do widget como gravada (cor/mensagem nulas = padrao; estilo como int).
            .ForMember(d => d.WidgetColor, opt => opt.MapFrom(s => s.WidgetColor))
            .ForMember(d => d.WidgetAvatarStyle, opt => opt.MapFrom(s => (int)s.WidgetAvatarStyle))
            .ForMember(d => d.WidgetAllowClose, opt => opt.MapFrom(s => s.WidgetAllowClose))
            .ForMember(d => d.WidgetGreeting, opt => opt.MapFrom(s => s.WidgetGreeting))
            .ForMember(d => d.HasTelegramBotToken, opt => opt.MapFrom(s => !string.IsNullOrEmpty(s.TelegramBotToken)))
            .ForMember(d => d.HasTelegramWebhookSecret, opt => opt.MapFrom(s => !string.IsNullOrEmpty(s.TelegramWebhookSecret)))
            .ForMember(d => d.HasWhatsappToken, opt => opt.MapFrom(s => !string.IsNullOrEmpty(s.WhatsappToken)));

        CreateMap<Agent, AgentChatConfigInfo>()
            .ForMember(d => d.DisplayName, opt => opt.Ignore())
            .ForMember(d => d.ImageUrl, opt => opt.Ignore())
            // Feature 039: aparencia ja resolvida com os padroes (so dados de exibicao).
            .ForMember(d => d.Color, opt => opt.MapFrom(s => AgentWidgetAppearance.ResolveColor(s.WidgetColor)))
            .ForMember(d => d.AvatarStyle, opt => opt.MapFrom(s => AgentWidgetAppearance.ToStyleKey(s.WidgetAvatarStyle)))
            .ForMember(d => d.AllowClose, opt => opt.MapFrom(s => s.WidgetAllowClose))
            .ForMember(d => d.Greeting, opt => opt.MapFrom(s => AgentWidgetAppearance.ResolveGreeting(s.WidgetGreeting)));

        CreateMap<AgentInsertInfo, Agent>()
            .ForMember(d => d.AgentId, opt => opt.Ignore())
            .ForMember(d => d.Slug, opt => opt.Ignore())
            .ForMember(d => d.Status, opt => opt.Ignore())
            .ForMember(d => d.TelegramWebhookSecret, opt => opt.Ignore())
            .ForMember(d => d.WhatsappToken, opt => opt.Ignore())
            // O token do bot e tratado no service: vazio mantem o salvo (a API nunca o devolve).
            .ForMember(d => d.TelegramBotToken, opt => opt.Ignore())
            .ForMember(d => d.AiApiKeyEncrypted, opt => opt.Ignore())
            .ForMember(d => d.SystemPrompt, opt => opt.Ignore())
            .ForMember(d => d.ChatModel, opt => opt.Ignore())
            .ForMember(d => d.AiMode, opt => opt.Ignore())
            .ForMember(d => d.AiProvider, opt => opt.Ignore())
            .ForMember(d => d.AiApiFormat, opt => opt.Ignore())
            .ForMember(d => d.AiBaseUrl, opt => opt.Ignore())
            .ForMember(d => d.TokenBalances, opt => opt.Ignore())
            .ForMember(d => d.PowerBIEnabled, opt => opt.Ignore())
            // O dono vem do service (usuario do token), nunca do corpo da requisicao.
            .ForMember(d => d.OwnerUserId, opt => opt.Ignore())
            .ForMember(d => d.Owner, opt => opt.Ignore())
            .ForMember(d => d.Members, opt => opt.Ignore())
            .ForMember(d => d.CreatedAt, opt => opt.Ignore())
            .ForMember(d => d.UpdatedAt, opt => opt.Ignore())
            .ForMember(d => d.KnowledgeFiles, opt => opt.Ignore())
            .ForMember(d => d.ChatSessions, opt => opt.Ignore())
            .ForMember(d => d.PowerBIDatasets, opt => opt.Ignore())
            .ForMember(d => d.PowerBIConfig, opt => opt.Ignore())
            // Feature 028: plano so pelo AgentService (criacao) e pelo AgentPlanService (troca).
            .ForMember(d => d.PlanKey, opt => opt.Ignore())
            .ForMember(d => d.BillingCycle, opt => opt.Ignore())
            .ForMember(d => d.PlanStartedAt, opt => opt.Ignore())
            .ForMember(d => d.PlanRenewsAt, opt => opt.Ignore())
            .ForMember(d => d.Image, opt => opt.Ignore())
            // Feature 030: a imagem pronta so muda pelo AgentImageService.
            .ForMember(d => d.ImagePreset, opt => opt.Ignore())
            .ForMember(d => d.PlanChanges, opt => opt.Ignore())
            .ForMember(d => d.TokenPacks, opt => opt.Ignore())
            .ForMember(d => d.TokenLots, opt => opt.Ignore())
            // Feature 039: a aparencia so muda por AgentWidgetAppearance.Apply (nulo = manter).
            .ForMember(d => d.WidgetColor, opt => opt.Ignore())
            .ForMember(d => d.WidgetAvatarStyle, opt => opt.Ignore())
            .ForMember(d => d.WidgetAllowClose, opt => opt.Ignore())
            .ForMember(d => d.WidgetGreeting, opt => opt.Ignore());
    }
}
