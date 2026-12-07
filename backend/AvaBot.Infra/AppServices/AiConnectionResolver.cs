using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Options;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Monta a conexao efetiva de um agente (feature 027, data-model "Conexao resolvida por chamada").
/// A chave e decifrada so aqui, a cada chamada.
/// </summary>
public class AiConnectionResolver : IAiConnectionResolver
{
    private readonly IAgentRepository<Agent> _agentRepository;
    private readonly ISecretProtector _secretProtector;
    private readonly AiModelsSettings _catalog;
    private readonly AvaBotModelsSettings _avabot;

    public AiConnectionResolver(
        IAgentRepository<Agent> agentRepository,
        ISecretProtector secretProtector,
        IOptions<AiModelsSettings> catalog,
        IOptions<AvaBotModelsSettings> avabot)
    {
        _agentRepository = agentRepository;
        _secretProtector = secretProtector;
        _catalog = catalog.Value;
        _avabot = avabot.Value;
    }

    public async Task<AiConnection> ResolveAsync(long agentId)
    {
        var agent = await _agentRepository.GetByIdAsync(agentId)
            ?? throw new InvalidOperationException("Agente nao encontrado para usar os recursos de IA.");

        if (agent.AiMode == AiMode.AvaBot)
            return AvaBot();

        if (agent.AiProvider == null || string.IsNullOrEmpty(agent.AiApiKeyEncrypted))
            throw new MissingAiKeyException();

        return Own(
            agent.AiProvider.Value,
            agent.AiApiFormat,
            agent.AiBaseUrl,
            agent.ChatModel,
            _secretProtector.Unprotect(agent.AiApiKeyEncrypted));
    }

    public AiConnection AvaBot(bool requireKey = true)
    {
        if (requireKey && !_avabot.IsConfigured)
            throw new AvaBotModelsNotConfiguredException();

        var format = AiModelsSettings.FormatFor(_avabot.Provider, _avabot.ApiFormat);
        return new AiConnection
        {
            Mode = AiMode.AvaBot,
            Provider = _avabot.Provider,
            Format = format,
            BaseUrl = PickUrl(_avabot.BaseUrl, _avabot.Provider, format),
            Model = _avabot.Model,
            ApiKey = _avabot.ApiKey,
            EnableThinking = _avabot.Provider == AiProvider.Qwen ? _avabot.EnableThinking : null
        };
    }

    public AiConnection Own(AiProvider provider, AiApiFormat? format, string? baseUrl, string model, string apiKey)
    {
        var effectiveFormat = AiModelsSettings.FormatFor(provider, format);
        return new AiConnection
        {
            Mode = AiMode.Own,
            Provider = provider,
            Format = effectiveFormat,
            // So o Qwen aceita URL propria; OpenAI e Claude usam sempre a URL do catalogo.
            BaseUrl = PickUrl(provider == AiProvider.Qwen ? baseUrl : null, provider, effectiveFormat),
            Model = model,
            ApiKey = apiKey
        };
    }

    private string PickUrl(string? configured, AiProvider provider, AiApiFormat format) =>
        string.IsNullOrWhiteSpace(configured)
            ? _catalog.DefaultUrl(provider, format)
            : configured.Trim().TrimEnd('/');
}
