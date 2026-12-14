using System.Threading.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040 (research R3): limites de ritmo das conversas publicas, contados em memoria (a API roda com uma
/// replica; reiniciar zera as contagens, e o teto diario no banco continua sendo o freio final). Limite 0 desliga.
/// </summary>
public sealed class ChatRateLimiter : IDisposable
{
    private static readonly TimeSpan NoticeWindow = TimeSpan.FromMinutes(1);

    private readonly PartitionedRateLimiter<string> _questions;
    private readonly PartitionedRateLimiter<string> _contacts;
    private readonly PartitionedRateLimiter<string> _sessions;
    private readonly PartitionedRateLimiter<string> _connections;
    private readonly IMemoryCache _cache;
    private readonly ChatLimitsSettings _limits;

    public ChatRateLimiter(IOptions<ChatLimitsSettings> options, IMemoryCache cache)
    {
        _limits = options.Value;
        _cache = cache;
        _questions = PerMinute(_limits.QuestionsPerMinutePerSession);
        _contacts = PerMinute(_limits.MessagesPerMinutePerContact);
        _sessions = PartitionedRateLimiter.Create<string, string>(key => _limits.SessionsPerHourPerOrigin <= 0
            ? RateLimitPartition.GetNoLimiter(key)
            : RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = _limits.SessionsPerHourPerOrigin,
                Window = TimeSpan.FromHours(1),
                QueueLimit = 0
            }));
        _connections = PartitionedRateLimiter.Create<string, string>(key => _limits.ConnectionsPerOrigin <= 0
            ? RateLimitPartition.GetNoLimiter(key)
            : RateLimitPartition.GetConcurrencyLimiter(key, _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = _limits.ConnectionsPerOrigin,
                QueueLimit = 0
            }));
    }

    private static PartitionedRateLimiter<string> PerMinute(int permits) =>
        PartitionedRateLimiter.Create<string, string>(key => permits <= 0
            ? RateLimitPartition.GetNoLimiter(key)
            : RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0
            }));

    private static bool TryAcquire(PartitionedRateLimiter<string> limiter, string key)
    {
        using var lease = limiter.AttemptAcquire(key);
        return lease.IsAcquired;
    }

    /// <summary>Pergunta numa conversa do site (por sessao).</summary>
    public bool TryQuestion(long sessionId) => TryAcquire(_questions, $"session:{sessionId}");

    /// <summary>Mensagem de um chat do Telegram ou numero do WhatsApp.</summary>
    public bool TryContactMessage(AiUsageChannel channel, long agentId, string contact) =>
        TryAcquire(_contacts, $"{AiUsageChannelNames.ToKey(channel)}:{agentId}:{contact}");

    /// <summary>Conversa nova no agente, pela origem. Sem origem conhecida, nao limita.</summary>
    public bool TryStartSession(long agentId, string? originKey) =>
        string.IsNullOrEmpty(originKey) || TryAcquire(_sessions, $"start:{agentId}:{originKey}");

    /// <summary>
    /// Conexao em tempo real pela origem; devolve a vaga (liberar ao fechar a conexao) ou null se a origem ja tem
    /// conexoes demais. Sem origem conhecida, devolve uma vaga vazia.
    /// </summary>
    public IDisposable? TryOpenConnection(string? originKey)
    {
        if (string.IsNullOrEmpty(originKey))
            return NoLease.Instance;
        var lease = _connections.AttemptAcquire(originKey);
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
