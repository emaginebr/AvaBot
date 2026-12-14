using System.Text.Json;
using AutoMapper;
using FluentValidation;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using AvaBot.API.Mcp;
using AvaBot.API.Validators;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.Application.Services.AgentFunctions;

/// <summary>
/// Monta o ambiente das funcoes do agente (feature 029): AgentService e politica de plano reais sobre um
/// repositorio de agentes mockado, o runner real com o registro de uso guardado em memoria e um
/// ServiceCollection onde cada teste registra os services que a funcao resolve pelo contexto.
/// Registre os services antes da primeira execucao: o provider e montado uma vez.
/// </summary>
public sealed class AgentFunctionTestContext
{
    public const long OwnerId = 7;
    public const long MemberId = 8;
    public const long AgentId = 12;
    public const long TokenId = 3;
    public const string TokenName = "Claude";
    public const string PanelUserName = "Ana";

    private IServiceProvider? _provider;

    public Mock<IAgentRepository<Agent>> Agents { get; } = new();
    public Mock<IAgentFunctionLogRepository<AgentFunctionLog>> Logs { get; } = new();
    public List<AgentFunctionLog> WrittenLogs { get; } = new();
    public IServiceCollection Services { get; } = new ServiceCollection();
    public IMapper Mapper { get; }
    public IAgentPlanPolicy PlanPolicy { get; }
    public AgentService AgentService { get; }
    public AgentFunctionCatalog Catalog => AgentFunctionCatalog.Default;

    public AgentFunctionTestContext()
    {
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<AgentProfile>();
        expr.AddProfile<McpProfile>();
        expr.AddProfile<KnowledgeFileProfile>();
        expr.AddProfile<ChatSessionProfile>();
        expr.AddProfile<ChatMessageProfile>();
        expr.AddProfile<WhatsappAccessProfile>();
        Mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();

        PlanPolicy = ControllerTestHelpers.PlanPolicy();
        AgentService = ControllerTestHelpers.AgentService(Agents.Object, Mapper);

        Logs.Setup(l => l.InsertAsync(It.IsAny<AgentFunctionLog>()))
            .Callback<AgentFunctionLog>(WrittenLogs.Add)
            .Returns(Task.CompletedTask);
        Agents.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        Services.AddLogging();
        Services.AddSingleton(Mapper);
        Services.AddSingleton(PlanPolicy);
        Services.AddSingleton(new AvaBot.Application.Services.Chat.AgentChatLimits(Microsoft.Extensions.Options.Options.Create(new AvaBot.DTO.Settings.ChatLimitsSettings())));
        Services.AddSingleton(AgentService);
        Services.AddSingleton(ControllerTestHelpers.AiConfigService(
            Agents.Object, new AvaBotModelsSettings { Provider = AiProvider.Qwen, Model = "qwen-plus" }));

        // Mesmos validators do painel, pelo adaptador da API (IAgentFunctionInputValidator).
        Services.AddScoped<IAgentFunctionInputValidator, AgentFunctionInputValidator>();
        Services.AddSingleton<IValidator<AgentAiConfigUpdateInfo>>(new AgentAiConfigUpdateInfoValidator());
        Services.AddSingleton<IValidator<PowerBIDatasetInsertInfo>>(new PowerBIDatasetInsertInfoValidator());
        Services.AddSingleton<IValidator<WhatsappAccessConfigUpdateInfo>>(new WhatsappAccessConfigUpdateInfoValidator());
        Services.AddSingleton<IValidator<WhatsappContactInsertInfo>>(new WhatsappContactInsertInfoValidator());
        Services.AddSingleton<IValidator<WhatsappAccessRequestApproveInfo>>(new WhatsappAccessRequestApproveInfoValidator());
    }

    public IServiceProvider Provider => _provider ??= Services.BuildServiceProvider();

    public static Agent NewAgent(string planKey = PlanKeys.Max, long agentId = AgentId) => new()
    {
        AgentId = agentId,
        OwnerUserId = OwnerId,
        Name = "Suporte Loja",
        Slug = "suporte-loja",
        SystemPrompt = "prompt",
        ChatModel = "gpt-4o",
        Status = 1,
        PlanKey = planKey
    };

    /// <summary>O agente fica acessivel ao dono (e ao membro, se pedido) por id e por slug.</summary>
    public Agent Arrange(Agent agent, bool memberToo = false)
    {
        agent.OwnerUserId ??= OwnerId;
        foreach (var userId in memberToo ? new[] { OwnerId, MemberId } : new[] { OwnerId })
        {
            Agents.Setup(r => r.GetByIdAsync(agent.AgentId, userId)).ReturnsAsync(agent);
            Agents.Setup(r => r.GetBySlugAsync(agent.Slug, userId)).ReturnsAsync(agent);
        }
        Agents.Setup(r => r.GetByIdAsync(agent.AgentId)).ReturnsAsync(agent);
        Agents.Setup(r => r.GetBySlugAsync(agent.Slug)).ReturnsAsync(agent);
        return agent;
    }

    public Agent Arrange(string planKey = PlanKeys.Max) => Arrange(NewAgent(planKey));

    public const long PanelSessionId = 40;

    public AgentFunctionConfirmations Confirmations { get; } = new(new MemoryCache(new MemoryCacheOptions()));

    /// <summary>Provider do chat do painel sobre o mesmo catalogo, runner e confirmacoes.</summary>
    public AgentFunctionToolProvider ToolProvider(int? maxCallsPerMessage = null)
    {
        var settings = new Dictionary<string, string?>();
        if (maxCallsPerMessage.HasValue)
            settings[AgentFunctionToolProvider.MaxCallsConfigKey] = maxCallsPerMessage.Value.ToString();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        return new AgentFunctionToolProvider(Catalog, Runner(), Confirmations, AgentService, PlanPolicy, Provider, configuration,
            NullLogger<AgentFunctionToolProvider>.Instance);
    }

    /// <summary>Sessao gravada do chat do painel (POST sessions com channel=panel).</summary>
    public static ChatSession PanelSession(long panelUserId = OwnerId, long agentId = AgentId, long sessionId = PanelSessionId) => new()
    {
        ChatSessionId = sessionId,
        AgentId = agentId,
        Channel = AiUsageChannel.Panel,
        PanelUserId = panelUserId,
        UserName = PanelUserName
    };

    public AgentFunctionRunner Runner() =>
        new(AgentService, PlanPolicy, Logs.Object, NullLogger<AgentFunctionRunner>.Instance);

    public IAgentFunction Function(string name) =>
        Catalog.Find(name) ?? throw new InvalidOperationException($"Funcao fora do catalogo: {name}");

    public AgentFunctionContext Context(
        AgentFunctionSource source = AgentFunctionSource.Token,
        long? actingUserId = null,
        long agentId = AgentId,
        long? chatSessionId = null) => new()
    {
        // O runner troca pelo agente resolvido no repositorio (acessivel a quem age).
        Agent = new Agent { AgentId = agentId, OwnerUserId = OwnerId },
        ActingUserId = actingUserId ?? OwnerId,
        Source = source,
        TokenId = source == AgentFunctionSource.Token ? TokenId : null,
        TokenName = source == AgentFunctionSource.Token ? TokenName : null,
        UserName = source == AgentFunctionSource.Panel ? PanelUserName : null,
        ChatSessionId = chatSessionId,
        Services = Provider
    };

    public Task<AgentFunctionResult> RunAsync(
        string name,
        object? args = null,
        AgentFunctionSource source = AgentFunctionSource.Token,
        long? actingUserId = null,
        long agentId = AgentId) =>
        Runner().RunAsync(Function(name), Context(source, actingUserId, agentId), Args(args));

    public static JsonElement Args(object? args) =>
        JsonSerializer.SerializeToElement(args ?? new Dictionary<string, object?>());

    /// <summary>Resultado como o MCP serializa (McpToolResults.Ok).</summary>
    public static string Json(AgentFunctionResult result)
    {
        Assert.True(result.Success, $"A funcao falhou: {result.ErrorMessage}");
        return JsonSerializer.Serialize(result.Data, McpJson.Options);
    }

    public static string Error(AgentFunctionResult result)
    {
        Assert.False(result.Success, "A funcao deveria ter falhado");
        return result.ErrorMessage ?? string.Empty;
    }
}
