using Xunit;
using Moq;
using AvaBot.Application.Services.AiUsage;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AvaBot.Tests.Application.Services.AiUsage;

public class AiUsageWriterBackgroundServiceTest
{
    private readonly AiUsageQueue _queue = new(NullLogger<AiUsageQueue>.Instance);
    private readonly Mock<IAiUsageRepository<AiUsageRecord>> _repositoryMock = new();
    private readonly AiUsageWriterBackgroundService _sut;

    public AiUsageWriterBackgroundServiceTest()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _repositoryMock.Object);
        var provider = services.BuildServiceProvider();
        _sut = new AiUsageWriterBackgroundService(
            _queue, provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<AiUsageWriterBackgroundService>.Instance);
    }

    private void Enqueue(int count)
    {
        for (var i = 0; i < count; i++)
            _queue.Record(new AiUsageRecord { AgentId = 1, UsageType = AiUsageType.Chat, Provider = "openai", Model = "m", Operation = "chat" });
    }

    [Fact]
    public async Task WriteAvailableAsync_ShouldWriteInBatchesOfAtMost200()
    {
        Enqueue(250);
        var sizes = new List<int>();
        _repositoryMock.Setup(r => r.CreateManyAsync(It.IsAny<IReadOnlyList<AiUsageRecord>>()))
            .Callback((IReadOnlyList<AiUsageRecord> batch) => sizes.Add(batch.Count))
            .Returns(Task.CompletedTask);

        while (await _sut.WriteAvailableAsync() > 0) { }

        Assert.Equal(new[] { 200, 50 }, sizes);
    }

    [Fact]
    public async Task WriteAvailableAsync_ShouldDropTheBatchAndKeepGoing_WhenTheRepositoryFails()
    {
        Enqueue(AiUsageWriterBackgroundService.BatchSize + 1);
        var calls = 0;
        _repositoryMock.Setup(r => r.CreateManyAsync(It.IsAny<IReadOnlyList<AiUsageRecord>>()))
            .Returns(() => ++calls == 1 ? Task.FromException(new InvalidOperationException("db")) : Task.CompletedTask);

        var first = await _sut.WriteAvailableAsync();
        var second = await _sut.WriteAvailableAsync();

        Assert.Equal(AiUsageWriterBackgroundService.BatchSize, first);
        Assert.Equal(1, second);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task WriteAvailableAsync_ShouldNotTouchTheDatabase_WhenTheQueueIsEmpty()
    {
        var written = await _sut.WriteAvailableAsync();

        Assert.Equal(0, written);
        _repositoryMock.Verify(r => r.CreateManyAsync(It.IsAny<IReadOnlyList<AiUsageRecord>>()), Times.Never);
    }
}
