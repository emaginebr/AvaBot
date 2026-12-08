using AutoMapper;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Application.Profiles;

/// <summary>Tokens MCP do agente e registro de uso (feature 029). O hash nunca sai da camada de dados.</summary>
public class AgentMcpTokenProfile : Profile
{
    public AgentMcpTokenProfile()
    {
        CreateMap<AgentMcpToken, AgentMcpTokenInfo>()
            .ForMember(d => d.CreatedBy, opt => opt.MapFrom(s => s.CreatedBy != null ? s.CreatedBy.Name : null))
            .ForMember(d => d.Status, opt => opt.MapFrom(s => s.Status == AgentMcpToken.StatusActive ? "active" : "revoked"));

        // token e serverUrl sao preenchidos pelo controller, so na criacao.
        CreateMap<AgentMcpToken, AgentMcpTokenCreatedInfo>()
            .IncludeBase<AgentMcpToken, AgentMcpTokenInfo>()
            .ForMember(d => d.Token, opt => opt.Ignore())
            .ForMember(d => d.ServerUrl, opt => opt.Ignore());

        CreateMap<AgentFunctionLog, AgentFunctionLogInfo>()
            .ForMember(d => d.Source, opt => opt.MapFrom(s => s.Source.ToKey()))
            .ForMember(d => d.Author, opt => opt.MapFrom(s => s.Source == AgentFunctionSource.Panel
                ? (s.User != null ? s.User.Name : null)
                : (s.Token != null ? s.Token.Name : null)));
    }
}
