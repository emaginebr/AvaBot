using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Options;

namespace AvaBot.Application.Services.AiConfig;

/// <summary>
/// Tela "Modelos de IA" (feature 027, contracts/api.md): catalogo, configuracao de IA do agente e
/// teste de conexao. Nenhum metodo devolve chave de API.
/// </summary>
public class AgentAiConfigService
{
    public const string MissingKeyMessage = "Informe a chave de API.";
    public const string ModelNotInListMessage = "Escolha um modelo da lista.";
    public const string ProviderRequiredMessage = "Escolha o provedor.";
    public const string McpMissingKeyMessage = "Informe a chave de API no painel, em Modelos de IA.";

    private readonly IAgentRepository<Agent> _agentRepository;
    private readonly ISecretProtector _secretProtector;
    private readonly IAiConnectionResolver _resolver;
    private readonly IAiService _aiService;
    private readonly ITokenQuotaService _quota;
    private readonly AiModelsSettings _catalog;
    private readonly AvaBotModelsSettings _avabot;

    public AgentAiConfigService(
        IAgentRepository<Agent> agentRepository,
        ISecretProtector secretProtector,
        IAiConnectionResolver resolver,
        IAiService aiService,
        ITokenQuotaService quota,
        IOptions<AiModelsSettings> catalog,
        IOptions<AvaBotModelsSettings> avabot)
    {
        _agentRepository = agentRepository;
        _secretProtector = secretProtector;
        _resolver = resolver;
        _aiService = aiService;
        _quota = quota;
        _catalog = catalog.Value;
        _avabot = avabot.Value;
    }

    public string DefaultPrompt => DefaultSystemPrompt.Resolve(_avabot.DefaultSystemPrompt);

    public AiCatalogInfo GetCatalog() => new()
    {
        Providers = new[] { AiProvider.OpenAI, AiProvider.Qwen, AiProvider.Claude }
            .Select(p => new AiCatalogProviderInfo
            {
                Provider = p.ToKey(),
                Label = p.Label(),
                Models = _catalog.For(p).Models.ToList(),
                RequiresApiFormat = p == AiProvider.Qwen,
                DefaultUrls = p == AiProvider.Qwen
                    ? new Dictionary<string, string>
                    {
                        [AiApiFormat.OpenAICompatible.ToKey()] = _catalog.Qwen.OpenAICompatibleUrl,
                        [AiApiFormat.AnthropicCompatible.ToKey()] = _catalog.Qwen.AnthropicCompatibleUrl
                    }
                    : null
            })
            .ToList(),
        AvaBot = new AiAvaBotModelInfo
        {
            Provider = _avabot.Provider.ToKey(),
            ProviderLabel = _avabot.Provider.Label(),
            Model = _avabot.Model,
            Configured = _avabot.IsConfigured
        },
        DefaultSystemPrompt = DefaultPrompt
    };

    public async Task<AgentAiConfigInfo> GetAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        return await ToInfoAsync(agent);
    }

    public async Task<TokenQuotaInfo> GetQuotaAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        return await _quota.GetStatusAsync(agent.AgentId, agent.AiMode == AiMode.AvaBot);
    }

    /// <param name="allowKey">Falso no MCP: a chave nunca passa por ali.</param>
    public async Task<AgentAiConfigInfo> UpdateAsync(long agentId, AgentAiConfigUpdateInfo info, long userId, bool allowKey = true)
    {
        var agent = await LoadAsync(agentId, userId);

        if (info.SystemPrompt != null)
            agent.SystemPrompt = info.SystemPrompt.Trim();

        var mode = AiProviderNames.ParseMode(info.Mode) ?? agent.AiMode;
        var newKey = allowKey ? info.ApiKey?.Trim() : null;
        var hasNewKey = !string.IsNullOrEmpty(newKey);

        if (mode == AiMode.Own)
        {
            var provider = AiProviderNames.ParseProvider(info.Provider) ?? agent.AiProvider
                ?? throw new ArgumentException(ProviderRequiredMessage);
            var model = string.IsNullOrWhiteSpace(info.Model) ? agent.ChatModel : info.Model.Trim();
            EnsureModelAllowed(provider, model, agent);

            var providerChanged = agent.AiProvider != provider;
            var keepsSavedKey = !providerChanged && !info.RemoveApiKey && !string.IsNullOrEmpty(agent.AiApiKeyEncrypted);
            if (!hasNewKey && !keepsSavedKey)
                throw new ArgumentException(allowKey ? MissingKeyMessage : McpMissingKeyMessage);

            agent.AiMode = AiMode.Own;
            agent.AiProvider = provider;
            agent.ChatModel = model;
            agent.AiApiFormat = provider == AiProvider.Qwen
                ? AiProviderNames.ParseFormat(info.ApiFormat) ?? agent.AiApiFormat ?? AiApiFormat.OpenAICompatible
                : null;
            agent.AiBaseUrl = provider == AiProvider.Qwen && !string.IsNullOrWhiteSpace(info.BaseUrl)
                ? info.BaseUrl.Trim().TrimEnd('/')
                : null;
            if (hasNewKey)
                agent.AiApiKeyEncrypted = _secretProtector.Protect(newKey!);
        }
        else
        {
            agent.AiMode = AiMode.AvaBot;
            // A configuracao propria fica guardada para quando o usuario voltar; so a chave sai a pedido
            // ou ao trocar de provedor (contracts/api.md, "Efeitos").
            var provider = AiProviderNames.ParseProvider(info.Provider);
            if (info.RemoveApiKey || (provider != null && provider != agent.AiProvider && !hasNewKey))
                agent.AiApiKeyEncrypted = null;
            if (provider != null && provider != agent.AiProvider)
            {
                // A configuracao propria guardada passa a ser do provedor novo, para a chave (nova ou
                // apagada acima) nunca ficar ligada ao provedor errado.
                var models = _catalog.For(provider.Value).Models;
                var requested = info.Model?.Trim();
                agent.AiProvider = provider;
                agent.ChatModel = !string.IsNullOrEmpty(requested) && models.Contains(requested)
                    ? requested
                    : models.FirstOrDefault() ?? "";
                agent.AiApiFormat = provider == AiProvider.Qwen
                    ? AiProviderNames.ParseFormat(info.ApiFormat) ?? AiApiFormat.OpenAICompatible
                    : null;
                agent.AiBaseUrl = null;
            }
            if (hasNewKey)
                agent.AiApiKeyEncrypted = _secretProtector.Protect(newKey!);
        }

        agent.UpdatedAt = DateTime.UtcNow;
        await _agentRepository.UpdateAsync(agent);
        return await ToInfoAsync(agent);
    }

    public async Task<AiConnectionTestResultInfo> TestAsync(long agentId, AgentAiConfigUpdateInfo info, long userId, CancellationToken cancellationToken = default)
    {
        var agent = await LoadAsync(agentId, userId);
        var mode = AiProviderNames.ParseMode(info.Mode) ?? agent.AiMode;

        AiConnection connection;
        if (mode == AiMode.AvaBot)
        {
            if (!_avabot.IsConfigured)
                return new AiConnectionTestResultInfo { Success = false, Message = AiServiceUnavailable.Message };
            connection = _resolver.AvaBot();
        }
        else
        {
            var provider = AiProviderNames.ParseProvider(info.Provider) ?? agent.AiProvider
                ?? throw new ArgumentException(ProviderRequiredMessage);
            var model = string.IsNullOrWhiteSpace(info.Model) ? agent.ChatModel : info.Model.Trim();
            EnsureModelAllowed(provider, model, agent);

            var key = info.ApiKey?.Trim();
            if (string.IsNullOrEmpty(key))
            {
                if (agent.AiProvider != provider || string.IsNullOrEmpty(agent.AiApiKeyEncrypted))
                    throw new ArgumentException(MissingKeyMessage);
                key = _secretProtector.Unprotect(agent.AiApiKeyEncrypted);
            }

            connection = _resolver.Own(provider, AiProviderNames.ParseFormat(info.ApiFormat), info.BaseUrl, model, key);
        }

        var result = await _aiService.TestConnectionAsync(agent.AgentId, connection, withTools: agent.PowerBIEnabled, cancellationToken);
        return new AiConnectionTestResultInfo { Success = result.Success, Message = result.Message };
    }

    /// <summary>Preenche provedor e modelo do sistema nos agentes do modo AvaBot (AgentInfo e MCP).</summary>
    public void ApplyEffective(AgentInfo info)
    {
        if (info.AiMode == AiMode.Own.ToKey()) return;
        info.AiProvider = _avabot.Provider.ToKey();
        info.AiModel = _avabot.Model;
    }

    public void ApplyEffective(AgentMcpSummaryInfo info)
    {
        if (info.AiMode == AiMode.Own.ToKey()) return;
        info.AiProvider = _avabot.Provider.ToKey();
        info.AiModel = _avabot.Model;
    }

    private void EnsureModelAllowed(AiProvider provider, string model, Agent agent)
    {
        if (string.IsNullOrWhiteSpace(model))
            throw new ArgumentException(ModelNotInListMessage);

        // O modelo atual do agente continua aceito mesmo fora da lista (agentes migrados).
        var isCurrent = agent.AiProvider == provider && string.Equals(agent.ChatModel, model, StringComparison.Ordinal);
        if (!isCurrent && !_catalog.For(provider).Models.Contains(model))
            throw new ArgumentException(ModelNotInListMessage);
    }

    private async Task<Agent> LoadAsync(long agentId, long userId) =>
        await _agentRepository.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");

    private async Task<AgentAiConfigInfo> ToInfoAsync(Agent agent)
    {
        var own = agent.AiMode == AiMode.Own;
        return new AgentAiConfigInfo
        {
            AgentId = agent.AgentId,
            SystemPrompt = agent.SystemPrompt,
            Mode = agent.AiMode.ToKey(),
            Provider = agent.AiProvider?.ToKey(),
            Model = agent.AiProvider != null ? agent.ChatModel : null,
            ApiFormat = agent.AiApiFormat?.ToKey(),
            BaseUrl = agent.AiBaseUrl,
            HasApiKey = !string.IsNullOrEmpty(agent.AiApiKeyEncrypted),
            Quota = await _quota.GetStatusAsync(agent.AgentId, !own)
        };
    }
}
