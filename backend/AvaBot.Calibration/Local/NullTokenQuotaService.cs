using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Calibration.Local;

/// <summary>
/// A calibracao usa a chave OpenAI do proprio usuario (modelos proprios): a cota da AvaBot nao se
/// aplica e nao ha banco (feature 027).
/// </summary>
public class NullTokenQuotaService : ITokenQuotaService
{
    public Task EnsureAvailableAsync(long agentId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DebitAsync(long agentId, long tokens) => Task.CompletedTask;

    public Task<TokenQuotaInfo> GetStatusAsync(long agentId, bool appliesToAgent) =>
        Task.FromResult(new TokenQuotaInfo { AppliesToAgent = false });
}
