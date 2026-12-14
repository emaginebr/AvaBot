using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.Application.Services.Chat;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.ChatProtection;

/// <summary>Feature 040: monta as pecas da protecao das conversas com dependencias simuladas.</summary>
public sealed class ChatTestFactory
{
    public ChatLimitsSettings Limits { get; } = new();
    public Mock<IChatMessageRepository<ChatMessage>> Messages { get; } = new();
    public Mock<IAgentDailyUsageRepository> DailyUsage { get; } = new();
    public Mock<IChatBlockRepository> Blocks { get; } = new();
    public Mock<ITokenQuotaService> Quota { get; } = new();
    public Mock<IUserRepository<User>> Users { get; } = new();
    public Mock<IEmailNotificationService> Emails { get; } = new();
    public MemoryCache Cache { get; } = new(new MemoryCacheOptions());
    public DateTime UtcNow { get; set; } = new(2026, 12, 13, 15, 0, 0, DateTimeKind.Utc);

    public ChatTestFactory()
    {
        Blocks.Setup(b => b.ListAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>())).ReturnsAsync(new List<ChatBlockCount>());
    }

    public IOptions<ChatLimitsSettings> Options => Microsoft.Extensions.Options.Options.Create(Limits);

    public ChatRateLimiter RateLimiter() => new(Cache);

    public AgentChatLimits AgentLimits() => new(Options);

    public Mock<IAgentSecurityChangeRepository<AgentSecurityChange>> Changes { get; } = new();

    public DailyCapService DailyCap() =>
        new(DailyUsage.Object, AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), Options, () => UtcNow);

    public ChatBlockService BlockService() => new(Blocks.Object, NullLogger<ChatBlockService>.Instance);

    public ChatAlertService Alerts() => new(DailyUsage.Object, Users.Object, Emails.Object, NullLogger<ChatAlertService>.Instance);

    public ChatGuard Guard(ChatRateLimiter? rate = null) =>
        new(rate ?? RateLimiter(), Messages.Object, DailyCap(), Quota.Object, BlockService(), Alerts(), Cache, Options, AgentLimits());
}
