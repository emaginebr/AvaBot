using System.Text.Json;
using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using AvaBot.Application.Profiles;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Profiles;

/// <summary>Feature 040 (FR-023): origem da sessao (IP, navegador e site) fica so no banco, nunca nas respostas.</summary>
public class ChatSessionOriginPrivacyTest
{
    [Fact]
    public void ChatSessionInfo_ShouldNotCarryTheOrigin()
    {
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<ChatSessionProfile>();
        var mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();
        var session = new ChatSession
        {
            ChatSessionId = 1, AgentId = 7, ClientIp = "200.1.2.3", UserAgent = "Mozilla/5.0 Teste", OriginSite = "https://cliente.com.br"
        };

        var json = JsonSerializer.Serialize(mapper.Map<ChatSessionInfo>(session));

        Assert.DoesNotContain("200.1.2.3", json);
        Assert.DoesNotContain("Mozilla", json);
        Assert.DoesNotContain("cliente.com.br", json);
    }

    [Fact]
    public void Dtos_ShouldNotCarryTheWhatsappWebhookSecret()
    {
        Assert.Null(typeof(AgentInfo).GetProperty("WhatsappWebhookSecret"));
        Assert.Null(typeof(AgentMcpInfo).GetProperty("WhatsappWebhookSecret"));
        Assert.Null(typeof(WhatsappStatusInfo).GetProperty("WhatsappWebhookSecret"));
        Assert.Null(typeof(WhatsappMcpInfo).GetProperty("WhatsappWebhookSecret"));
    }
}
