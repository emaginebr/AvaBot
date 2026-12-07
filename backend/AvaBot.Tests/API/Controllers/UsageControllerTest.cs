using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;
using AvaBot.API.Controllers;
using AvaBot.Application.Services.AiUsage;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Controllers;

public class UsageControllerTest
{
    private const long UserId = 11;
    private readonly Mock<IAiUsageRepository<AiUsageRecord>> _repositoryMock = new();
    private readonly UsageController _sut;

    public UsageControllerTest()
    {
        _repositoryMock
            .Setup(r => r.GetDailyAggregatesAsync(It.IsAny<long>(), It.IsAny<DateTime>(), It.IsAny<DateTime>()))
            .ReturnsAsync(new List<AiUsageDailyAggregate>());
        _sut = new UsageController(new AiUsageQueryService(_repositoryMock.Object)).WithUser(UserId);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(14)]
    [InlineData(30)]
    public async Task GetSummary_ShouldReturnOk_ForTheTogglePeriods(int days)
    {
        var result = await _sut.GetSummary(days);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<Result<TokenUsageSummaryInfo>>(ok.Value);
        Assert.True(body.Sucesso);
        Assert.Equal(days, body.Dados!.Days);
        Assert.Equal(days, body.Dados.Daily.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(15)]
    public async Task GetSummary_ShouldReturnBadRequest_ForOtherPeriods(int? days)
    {
        var result = await _sut.GetSummary(days);

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        var body = Assert.IsType<Result<object>>(bad.Value);
        Assert.False(body.Sucesso);
        Assert.Equal("Período inválido. Use 7, 14 ou 30 dias.", body.Mensagem);
        _repositoryMock.Verify(r => r.GetDailyAggregatesAsync(It.IsAny<long>(), It.IsAny<DateTime>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task GetSummary_ShouldQueryWithTheLoggedUser()
    {
        await _sut.GetSummary(7);

        _repositoryMock.Verify(r => r.GetDailyAggregatesAsync(UserId, It.IsAny<DateTime>(), It.IsAny<DateTime>()), Times.Once);
    }
}
