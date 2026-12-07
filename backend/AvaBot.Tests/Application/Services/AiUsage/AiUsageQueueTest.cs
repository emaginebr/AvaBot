using Xunit;
using AvaBot.Application.Services.AiUsage;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using Microsoft.Extensions.Logging.Abstractions;

namespace AvaBot.Tests.Application.Services.AiUsage;

public class AiUsageQueueTest
{
    private static AiUsageRecord NewRecord(long agentId = 1) =>
        new() { AgentId = agentId, UsageType = AiUsageType.Chat, Provider = "openai", Model = "gpt-4o", Operation = "chat" };

    [Fact]
    public void Record_ShouldEnqueue_WhenThereIsRoom()
    {
        var queue = new AiUsageQueue(NullLogger<AiUsageQueue>.Instance);

        queue.Record(NewRecord(7));

        Assert.True(queue.Reader.TryRead(out var read));
        Assert.Equal(7, read!.AgentId);
    }

    [Fact]
    public void Record_ShouldDiscardWithoutThrowing_WhenTheQueueIsFull()
    {
        var queue = new AiUsageQueue(NullLogger<AiUsageQueue>.Instance, capacity: 2);

        queue.Record(NewRecord(1));
        queue.Record(NewRecord(2));
        var exception = Record.Exception(() => queue.Record(NewRecord(3)));

        Assert.Null(exception);
        Assert.Equal(2, queue.Reader.Count);
    }
}
