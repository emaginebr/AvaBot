using System.Threading.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using AvaBot.DTO;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040 (research R3): limites de ritmo das conversas publicas, contados em memoria (a API roda com uma
/// replica; reiniciar zera as contagens, e o teto diario no banco continua sendo o freio final). Limite 0 desliga.
/// </summary>
public sealed class ChatRateLimiter : IDisposable
{
    private static readonly TimeSpan NoticeWindow = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Feature 041: o limite vem do agente a cada chamada. A chave da particao leva o agente e o valor, entao um valor
    /// novo cria outro limitador na hora (a contagem da janela recomeca); o antigo fica ocioso e e descartado.
    /// </summary>
    private readonly record struct Request(string Key, int Limit)
    {
        public string PartitionKey => $"{Key}|{Limit}";
    }

    private readonly PartitionedRateLimiter<Request> _questions;
    private readonly PartitionedRateLimiter<Request> _contacts;
    private readonly PartitionedRateLimiter<Request> _sessions;
    private readonly PartitionedRateLimiter<Request> _connections;
    private readonly IMemoryCache _cache;

    public ChatRateLimiter(IMemoryCache cache)
    {
        _cache = cache;
        _questions = PerMinute();
        _contacts = PerMinute();
        _sessions = PartitionedRateLimiter.Create<Request, string>(r => r.Limit <= 0
            ? RateLimitPartition.GetNoLimiter(r.PartitionKey)
            : RateLimitPartition.GetFixedWindowLimiter(r.PartitionKey, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = r.Limit,
                Window = TimeSpan.FromHours(1),
                QueueLimit = 0
            }));
        _connections = PartitionedRateLimiter.Create<Request, string>(r => r.Limit <= 0
            ? RateLimitPartition.GetNoLimiter(r.PartitionKey)
            : RateLimitPartition.GetConcurrencyLimiter(r.PartitionKey, _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = r.Limit,
                QueueLimit = 0
            }));
    }

    private static PartitionedRateLimiter<Request> PerMinute() =>
        PartitionedRateLimiter.Create<Request, string>(r => r.Limit <= 0
            ? RateLimitPartition.GetNoLimiter(r.PartitionKey)
            : RateLimitPartition.GetSlidingWindowLimiter(r.PartitionKey, _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = r.Limit,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0
            }));

    private static bool TryAcquire(PartitionedRateLimiter<Request> limiter, Request request)
    {
        using var lease = limiter.AttemptAcquire(request);
        return lease.IsAcquired;
    }

    /// <summary>Pergunta numa conversa do site (por sessao), com o limite por minuto do agente.</summary>
    public bool TryQuestion(long agentId, long sessionId, int limit) =>
        TryAcquire(_questions, new Request($"session:{agentId}:{sessionId}", limit));

    /// <summary>Mensagem de um chat do Telegram ou numero do WhatsApp, com o limite por minuto do agente.</summary>
    public bool TryContactMessage(AiUsageChannel channel, long agentId, string contact, int limit) =>
        TryAcquire(_contacts, new Request($"{AiUsageChannelNames.ToKey(channel)}:{agentId}:{contact}", limit));

    /// <summary>Conversa nova no agente, pela origem. Sem origem conhecida, nao limita.</summary>
    public bool TryStartSession(long agentId, string? originKey, int limit) =>
        string.IsNullOrEmpty(originKey) || TryAcquire(_sessions, new Request($"start:{agentId}:{originKey}", limit));

    /// <summary>
    /// Conexao em tempo real aberta no agente pela origem. Devolve a vaga (liberar ao fechar) ou nulo quando a origem
    /// ja tem o maximo de conexoes abertas nesse agente. Sem origem conhecida, nao limita.
    /// </summary>
    public IDisposable? TryOpenConnection(long agentId, string? originKey, int limit)
    {
        if (string.IsNullOrEmpty(originKey))
            return NoLease.Instance;
        var lease = _connections.AttemptAcquire(new Request($"conn:{agentId}:{originKey}", limit));
        if (lease.IsAcquired)
            return lease;
        lease.Dispose();
        return null;
    }

    /// <summary>Aviso de recusa a um contato: no maximo um por minuto (Telegram e WhatsApp).</summary>
    public bool TryClaimNotice(string key)
    {
        var cacheKey = $"chat-refused-notice:{key}";
        if (_cache.TryGetValue(cacheKey, out _))
            return false;
        _cache.Set(cacheKey, true, NoticeWindow);
        return true;
    }

    public void Dispose()
    {
        _questions.Dispose();
        _contacts.Dispose();
        _sessions.Dispose();
        _connections.Dispose();
    }

    private sealed class NoLease : IDisposable
    {
        public static readonly NoLease Instance = new();
        public void Dispose() { }
    }
}
