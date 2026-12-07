using Xunit;
using Moq;
using AvaBot.Application.Services.AiUsage;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.AiUsage;

public class AiUsageQueryServiceTest
{
    private const long UserId = 5;
    // 12h UTC = 9h em Brasilia: hoje e 2026-12-07.
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IAiUsageRepository<AiUsageRecord>> _repositoryMock = new();
    private readonly AiUsageQueryService _sut;
    private DateTime _requestedFrom;
    private DateTime _requestedTo;

    public AiUsageQueryServiceTest()
    {
        _sut = new AiUsageQueryService(_repositoryMock.Object);
    }

    private void Arrange(params AiUsageDailyAggregate[] rows) =>
        _repositoryMock
            .Setup(r => r.GetDailyAggregatesAsync(UserId, It.IsAny<DateTime>(), It.IsAny<DateTime>()))
            .Callback((long _, DateTime from, DateTime to) => { _requestedFrom = from; _requestedTo = to; })
            .ReturnsAsync(rows.ToList());

    private static AiUsageDailyAggregate Row(string day, long input, long output, long agentId = 1, string agentName = "Atendimento",
        AiUsageType type = AiUsageType.Chat, int requests = 1) => new()
    {
        Day = DateTime.Parse(day),
        AgentId = agentId,
        AgentName = agentName,
        UsageType = type,
        InputTokens = input,
        OutputTokens = output,
        Requests = requests
    };

    [Fact]
    public async Task GetSummaryAsync_ShouldReturnOneEntryPerDay_FillingEmptyDaysWithZero()
    {
        Arrange(Row("2026-12-03", 100, 20), Row("2026-12-07", 50, 5));

        var summary = await _sut.GetSummaryAsync(UserId, 7, Now);

        Assert.Equal(7, summary.Daily.Count);
        Assert.Equal("2026-12-01", summary.From);
        Assert.Equal("2026-12-07", summary.To);
        Assert.Equal(new[] { "2026-12-01", "2026-12-02", "2026-12-03", "2026-12-04", "2026-12-05", "2026-12-06", "2026-12-07" },
            summary.Daily.Select(d => d.Date));
        Assert.Equal(120, summary.Daily[2].TotalTokens);
        Assert.Equal(0, summary.Daily[3].TotalTokens);
        Assert.Equal(55, summary.Daily[6].TotalTokens);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldSumTotalsAndRequests_OnlyForTheCurrentPeriod()
    {
        Arrange(
            Row("2026-12-02", 1000, 200, requests: 3),
            Row("2026-12-05", 500, 100, requests: 2),
            Row("2026-11-28", 9999, 1, requests: 9)); // periodo anterior

        var summary = await _sut.GetSummaryAsync(UserId, 7, Now);

        Assert.Equal(1500, summary.Total.InputTokens);
        Assert.Equal(300, summary.Total.OutputTokens);
        Assert.Equal(1800, summary.Total.TotalTokens);
        Assert.Equal(5, summary.Total.Requests);
        Assert.Equal(10000, summary.PreviousTotalTokens);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldComputeTheChangeAgainstThePreviousPeriod()
    {
        Arrange(Row("2026-12-04", 1100, 0), Row("2026-11-30", 1000, 0));

        var summary = await _sut.GetSummaryAsync(UserId, 7, Now);

        Assert.NotNull(summary.ChangeRatio);
        Assert.Equal(0.1, summary.ChangeRatio!.Value, 6);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldReturnNullChange_WhenThePreviousPeriodHasNoUsage()
    {
        Arrange(Row("2026-12-04", 1100, 0));

        var summary = await _sut.GetSummaryAsync(UserId, 7, Now);

        Assert.Equal(0, summary.PreviousTotalTokens);
        Assert.Null(summary.ChangeRatio);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldBreakDownByAgentInDescendingOrder_WithShares()
    {
        Arrange(
            Row("2026-12-02", 100, 0, agentId: 1, agentName: "Pequeno"),
            Row("2026-12-03", 250, 50, agentId: 2, agentName: "Grande"),
            Row("2026-12-04", 100, 0, agentId: 2, agentName: "Grande"));

        var summary = await _sut.GetSummaryAsync(UserId, 7, Now);

        Assert.Equal(new[] { "Grande", "Pequeno" }, summary.ByAgent.Select(a => a.AgentName));
        Assert.Equal(400, summary.ByAgent[0].TotalTokens);
        Assert.Equal(0.8, summary.ByAgent[0].Share, 6);
        Assert.Equal(0.2, summary.ByAgent[1].Share, 6);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldKeepASuspendedAgentThatHadUsage()
    {
        // O repositorio nao filtra por status: o agente suspenso chega nos agregados e aparece.
        Arrange(Row("2026-12-06", 300, 0, agentId: 9, agentName: "Suspenso"));

        var summary = await _sut.GetSummaryAsync(UserId, 7, Now);

        var agent = Assert.Single(summary.ByAgent);
        Assert.Equal(9, agent.AgentId);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldBreakDownByTypeWithCamelCaseNames_OnlyTypesWithUsage()
    {
        Arrange(
            Row("2026-12-02", 600, 100, type: AiUsageType.Chat),
            Row("2026-12-02", 50, 10, type: AiUsageType.SearchRewrite),
            Row("2026-12-03", 240, 0, type: AiUsageType.KnowledgeIngestion));

        var summary = await _sut.GetSummaryAsync(UserId, 7, Now);

        Assert.Equal(new[] { "chat", "knowledgeIngestion", "searchRewrite" }, summary.ByType.Select(t => t.Type));
        Assert.Equal(1.0, summary.ByType.Sum(t => t.Share), 6);
        Assert.DoesNotContain(summary.ByType, t => t.Type == "agentTest");
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldAskTheRepositoryForBothPeriods_FromTheStartOfTheLocalDayInUtc()
    {
        Arrange();

        await _sut.GetSummaryAsync(UserId, 14, Now);

        // Hoje (07/12) menos 27 dias = 10/11, 00h em Brasilia = 03h UTC.
        Assert.Equal(new DateTime(2026, 11, 10, 3, 0, 0), _requestedFrom);
        Assert.Equal(Now, _requestedTo);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldUseTheBrasiliaDay_LateAtNight()
    {
        Arrange();
        // 02h UTC de 08/12 ainda e 23h de 07/12 em Brasilia.
        var lateNight = new DateTime(2026, 12, 8, 2, 0, 0, DateTimeKind.Utc);

        var summary = await _sut.GetSummaryAsync(UserId, 7, lateNight);

        Assert.Equal("2026-12-07", summary.To);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(90)]
    public async Task GetSummaryAsync_ShouldRejectPeriodsOutsideTheToggle(int days)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _sut.GetSummaryAsync(UserId, days, Now));
    }
}
