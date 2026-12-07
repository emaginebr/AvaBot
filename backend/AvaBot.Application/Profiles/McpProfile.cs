using AutoMapper;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Application.Profiles;

/// <summary>
/// Projecoes do servidor MCP (feature 017): so indicadores de credencial, nunca o valor.
/// </summary>
public class McpProfile : Profile
{
    public McpProfile()
    {
        CreateMap<Agent, AgentMcpSummaryInfo>()
            .ForMember(d => d.Active, opt => opt.MapFrom(s => s.Status == 1))
            .ForMember(d => d.HasAiApiKey, opt => opt.MapFrom(s => !string.IsNullOrEmpty(s.AiApiKeyEncrypted)))
            .ForMember(d => d.AiMode, opt => opt.MapFrom(s => s.AiMode == AiMode.Own ? "own" : "avabot"))
            .ForMember(d => d.AiProvider, opt => opt.MapFrom(s => s.AiMode == AiMode.Own && s.AiProvider != null ? AiProviderNames.ToKey(s.AiProvider.Value) : null))
            .ForMember(d => d.AiModel, opt => opt.MapFrom(s => s.AiMode == AiMode.Own ? s.ChatModel : null))
            // Feature 028: plano e MCP vem do catalogo (IAgentPlanPolicy.Apply).
            .ForMember(d => d.Plano, opt => opt.Ignore())
            .ForMember(d => d.Mcp, opt => opt.Ignore());

        CreateMap<Agent, AgentMcpInfo>()
            .IncludeBase<Agent, AgentMcpSummaryInfo>()
            .ForMember(d => d.TelegramBotConfigured, opt => opt.MapFrom(s => !string.IsNullOrEmpty(s.TelegramBotToken)))
            .ForMember(d => d.WhatsappConfigured, opt => opt.MapFrom(s => !string.IsNullOrEmpty(s.WhatsappToken)))
            .ForMember(d => d.Aviso, opt => opt.Ignore());

        // channel e messageCount sao preenchidos pelo SessionQueryService.
        CreateMap<ChatSession, ChatSessionMcpInfo>()
            .ForMember(d => d.Channel, opt => opt.Ignore())
            .ForMember(d => d.MessageCount, opt => opt.Ignore());

        CreateMap<ChatMessage, ChatMessageMcpInfo>()
            .ForMember(d => d.Role, opt => opt.MapFrom(s => s.SenderType == SenderType.User ? "visitante" : "agente"));
    }
}
