using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>Monta a <see cref="AiConnection"/> de um agente (feature 027, data-model).</summary>
public interface IAiConnectionResolver
{
    /// <summary>Conexao efetiva do agente. Lanca AvaBotModelsNotConfiguredException ou MissingAiKeyException.</summary>
    Task<AiConnection> ResolveAsync(long agentId);

    /// <summary>Conexao dos modelos da AvaBot (sem exigir chave quando <paramref name="requireKey"/> e falso).</summary>
    AiConnection AvaBot(bool requireKey = true);

    /// <summary>Conexao de modelos proprios a partir de valores informados (teste de conexao).</summary>
    AiConnection Own(AiProvider provider, AiApiFormat? format, string? baseUrl, string model, string apiKey);
}

/// <summary>Saldo de tokens dos modelos da AvaBot (feature 027; feature 033: lotes com validade).</summary>
public interface ITokenQuotaService
{
    /// <summary>Lanca TokenQuotaExceededException (e conta a mensagem bloqueada) quando nao ha saldo.</summary>
    Task EnsureAvailableAsync(long agentId, CancellationToken cancellationToken = default);

    /// <summary>Debita dos lotes pela expiracao mais proxima; nunca lanca (falha vira aviso no log).</summary>
    Task DebitAsync(long agentId, long tokens);

    Task<DTO.TokenQuotaInfo> GetStatusAsync(long agentId, bool appliesToAgent);
}
