using PayLink.BuildingBlocks.Contracts;
using PayLink.BuildingBlocks.InProcess;

namespace PayLink.Tests.BuildingBlocks;

public sealed class InProcessEventBusTests
{
    private sealed record TestIntegrationEvent(string Value, DateTimeOffset OccurredAt) : IIntegrationEvent;

    [Fact]
    public async Task PublishAsync_Delivers_To_Multiple_Subscribers_Registered_Before_Publish()
    {
        var bus = new InProcessEventBus();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        // Synchronous registration when ReadAllAsync is called, before iteration starts.
        var reader1 = bus.ReadAllAsync(cts.Token);
        var reader2 = bus.ReadAllAsync(cts.Token);

        var evt = new TestIntegrationEvent("startup-event", DateTimeOffset.UtcNow);
        await bus.PublishAsync(evt, cts.Token);

        await using var enum1 = reader1.GetAsyncEnumerator(cts.Token);
        await using var enum2 = reader2.GetAsyncEnumerator(cts.Token);

        Assert.True(await enum1.MoveNextAsync());
        Assert.True(await enum2.MoveNextAsync());
        Assert.Equal(evt, enum1.Current);
        Assert.Equal(evt, enum2.Current);
    }

    [Fact]
    public async Task Slow_Or_Stopped_Reader_Does_Not_Block_Publisher_Or_Other_Subscribers()
    {
        var bus = new InProcessEventBus();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        // Slow subscriber registers but never reads.
        _ = bus.ReadAllAsync(cts.Token);
        await using var activeEnum = bus.ReadAllAsync(cts.Token).GetAsyncEnumerator(cts.Token);

        const int count = 500;
        for (var i = 0; i < count; i++)
        {
            await bus.PublishAsync(new TestIntegrationEvent($"evt-{i}", DateTimeOffset.UtcNow), cts.Token);
        }

        for (var i = 0; i < count; i++)
        {
            Assert.True(await activeEnum.MoveNextAsync());
            Assert.Equal($"evt-{i}", Assert.IsType<TestIntegrationEvent>(activeEnum.Current).Value);
        }
    }

    [Fact]
    public async Task Disposing_Subscriber_Unsubscribes_Without_Blocking_Remaining_Subscribers()
    {
        var bus = new InProcessEventBus();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var enum1 = bus.ReadAllAsync(cts.Token).GetAsyncEnumerator(cts.Token);
        await using var enum2 = bus.ReadAllAsync(cts.Token).GetAsyncEnumerator(cts.Token);

        await enum1.DisposeAsync();

        var evt = new TestIntegrationEvent("after-dispose", DateTimeOffset.UtcNow);
        await bus.PublishAsync(evt, cts.Token);

        Assert.True(await enum2.MoveNextAsync());
        Assert.Equal(evt, enum2.Current);
    }
}
