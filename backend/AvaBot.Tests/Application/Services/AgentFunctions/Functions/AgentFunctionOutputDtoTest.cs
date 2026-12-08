using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using AvaBot.API.Mcp;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>
/// SC-002 (antes McpOutputDtoTest): nenhum DTO devolvido pelas funcoes do agente tem campo de segredo, nem
/// mascarado. Vale para o MCP por token e para o chat do painel, que serializam o mesmo DTO.
/// </summary>
public class AgentFunctionOutputDtoTest
{
    // DTOs de McpDTOs.cs, os de identidade da feature 029 e os do painel reutilizados pelas funcoes.
    public static IEnumerable<object[]> OutputTypes() =>
    [
        [typeof(AgentFunctionIdentityInfo)], [typeof(AgentFunctionIdentityAgentInfo)], [typeof(AgentFunctionIdentityTokenInfo)],
        [typeof(AgentFunctionIdentityUserInfo)], [typeof(AgentMcpSummaryInfo)], [typeof(AgentMcpInfo)], [typeof(AgentMcpPlanInfo)],
        [typeof(AgentProfileUpdateInfo)],
        [typeof(ChatSessionMcpInfo)], [typeof(ChatMessageMcpInfo)], [typeof(PowerBIMcpInfo)],
        [typeof(TelegramMcpInfo)], [typeof(WhatsappMcpInfo)], [typeof(KnowledgeDocumentMcpInsertInfo)], [typeof(McpMessageInfo)],
        [typeof(PowerBIDatasetInfo)], [typeof(PowerBIConnectionTestInfo)], [typeof(PowerBIWorkspaceInfo)],
        [typeof(PowerBIDatasetSchemaInfo)], [typeof(KnowledgeFileInfo)], [typeof(AgentTestResultInfo)],
        [typeof(PowerBIQueryLogInfo)], [typeof(PowerBIQueryLogPageInfo)],
        // Controle de acesso do WhatsApp (feature 018)
        [typeof(WhatsappAccessConfigInfo)], [typeof(WhatsappAccessMessageInfo)], [typeof(WhatsappContactInfo)],
        [typeof(WhatsappAccessRequestInfo)]
    ];

    private static readonly string[] ForbiddenFragments = ["secret", "token", "tenant", "clientid", "password", "senha"];

    // quem_sou_eu devolve { token: { nome } }: o objeto descreve QUAL token age (so o nome), nunca o valor.
    private static readonly HashSet<string> AllowedNames = new(StringComparer.Ordinal)
    {
        $"{nameof(AgentFunctionIdentityInfo)}.{nameof(AgentFunctionIdentityInfo.Token)}",
        $"{nameof(AgentFunctionIdentityInfo)}.token"
    };

    private static IEnumerable<string> Names(Type type)
    {
        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            yield return prop.Name;
            var json = prop.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name;
            if (json != null) yield return json;
        }
    }

    [Theory]
    [MemberData(nameof(OutputTypes))]
    public void NoOutputDto_ShouldHaveASecretField(Type type)
    {
        foreach (var name in Names(type))
        {
            if (AllowedNames.Contains($"{type.Name}.{name}")) continue;

            Assert.False(AgentFunctionSecretGuard.ForbiddenKeys.Contains(name), $"{type.Name}.{name} e um campo proibido");

            var lower = name.ToLowerInvariant();
            foreach (var fragment in ForbiddenFragments)
                Assert.False(lower.Contains(fragment), $"{type.Name}.{name} contem '{fragment}'");

            // "apikey" so e aceito como indicador de presenca (hasAiApiKey), nunca como valor.
            if (lower.Contains("apikey"))
                Assert.StartsWith("has", lower);
        }
    }

    [Fact]
    public void IdentityTokenInfo_ShouldCarryOnlyTheTokenName()
    {
        var names = typeof(AgentFunctionIdentityTokenInfo).GetProperties().Select(p => p.Name).ToList();

        Assert.Equal(new[] { nameof(AgentFunctionIdentityTokenInfo.Nome) }, names);
    }

    [Fact]
    public void AgentMcpInfo_SerializedFromAnAgentWithSecrets_ShouldNotLeakAnyValue()
    {
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<McpProfile>();
        IMapper mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();

        var agent = new Agent
        {
            AgentId = 12,
            Name = "Suporte Loja",
            Slug = "suporte-loja",
            SystemPrompt = "prompt",
            ChatModel = "gpt-4o",
            Status = 1,
            AiApiKeyEncrypted = "ENC-sk-live-12345",
            TelegramBotName = "suporte_bot",
            TelegramBotToken = "123456:ABC-TOKEN-TELEGRAM",
            TelegramWebhookSecret = "WEBHOOK-SECRET-XYZ",
            WhatsappToken = "WPP-TOKEN-987",
            PowerBIEnabled = true
        };

        var json = JsonSerializer.Serialize(mapper.Map<AgentMcpInfo>(agent), McpJson.Options);

        Assert.Contains("\"hasAiApiKey\":true", json);
        Assert.Contains("\"telegramBotConfigured\":true", json);
        Assert.Contains("\"whatsappConfigured\":true", json);
        Assert.Contains("\"active\":true", json);
        foreach (var secret in new[] { "ENC-sk-live-12345", "123456:ABC-TOKEN-TELEGRAM", "WEBHOOK-SECRET-XYZ", "WPP-TOKEN-987" })
            Assert.DoesNotContain(secret, json);
        foreach (var key in new[] { "\"openAIApiKey\"", "\"apiKey\"", "\"aiApiKeyEncrypted\"", "\"telegramBotToken\"", "\"telegramWebhookSecret\"", "\"whatsappToken\"" })
            Assert.DoesNotContain(key, json);

        var summaryJson = JsonSerializer.Serialize(mapper.Map<AgentMcpSummaryInfo>(agent), McpJson.Options);
        Assert.DoesNotContain("TOKEN", summaryJson);
        Assert.DoesNotContain("systemPrompt", summaryJson);
    }

    [Fact]
    public void PowerBIMcpInfo_Serialized_ShouldNotCarryTenantClientOrSecret()
    {
        var info = new PowerBIMcpInfo
        {
            Enabled = true,
            CredentialConfigured = true,
            LastTestAt = DateTime.UtcNow,
            LastTestSuccess = true,
            LastTestMessage = "ok",
            Datasets = [new PowerBIDatasetInfo { PowerBIDatasetId = 1, Name = "Faturamento", WorkspaceId = "ws", DatasetId = "ds" }]
        };

        var json = JsonSerializer.Serialize(info, McpJson.Options).ToLowerInvariant();

        Assert.Contains("\"credentialconfigured\":true", json);
        Assert.DoesNotContain("tenantid", json);
        Assert.DoesNotContain("clientid", json);
        Assert.DoesNotContain("clientsecret", json);
        Assert.DoesNotContain("secret", json);
    }
}
