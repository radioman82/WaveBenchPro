using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WaveBenchPro.Tests;

public class PluginThreadTests
{
    [Fact]
    public async Task ExecutesCommandsOnDedicatedThread()
    {
        using var plugin = new PluginThread();
        var callerThread = Environment.CurrentManagedThreadId;
        var executedOn = await plugin.Post(() => Environment.CurrentManagedThreadId);
        Assert.Equal(plugin.ThreadId, executedOn);
        Assert.NotEqual(callerThread, executedOn);
    }

    [Fact]
    public async Task ExecutesCommandsInFifoOrder()
    {
        using var plugin = new PluginThread();
        var order = new List<int>();
        var tasks = new List<Task>();
        for (var i = 0; i < 100; i++)
        {
            var expected = i;
            tasks.Add(plugin.Post(() => { lock (order) order.Add(expected); }));
        }
        await Task.WhenAll(tasks);
        Assert.Equal(100, order.Count);
        for (var i = 0; i < 100; i++) Assert.Equal(i, order[i]);
    }

    [Fact]
    public async Task PostWithResult_ReturnsValue()
    {
        using var plugin = new PluginThread();
        var result = await plugin.Post(() => 42);
        Assert.Equal(42, result);
    }

    [Fact]
    public async Task Exception_InCommand_FaultsTask_AndThreadSurvives()
    {
        using var plugin = new PluginThread();
        await Assert.ThrowsAsync<InvalidOperationException>(() => plugin.Post(() => throw new InvalidOperationException("boom")));
        // Der Thread muss nach einem fehlschlagenden Kommando weiterarbeiten.
        var result = await plugin.Post(() => 7);
        Assert.Equal(7, result);
    }

    [Fact]
    public async Task TryPost_ReturnsFalse_WhenQueueFull()
    {
        using var plugin = new PluginThread(capacity: 1);
        using var gate = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();

        var first = plugin.Post(() => { started.Set(); gate.Wait(TimeSpan.FromSeconds(10)); });
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));

        // Ein Kommando läuft, die Queue (Kapazität 1) nimmt genau eines auf.
        var second = plugin.Post(() => { });
        var accepted = plugin.TryPost(() => { }, TimeSpan.FromMilliseconds(50), out var rejectedTask);
        Assert.False(accepted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => rejectedTask);

        gate.Set();
        await first;
        await second;
    }

    [Fact]
    public async Task Dispose_DrainsAcceptedCommands()
    {
        var plugin = new PluginThread();
        var executed = 0;
        var tasks = new List<Task>();
        for (var i = 0; i < 20; i++)
            tasks.Add(plugin.Post(() => Interlocked.Increment(ref executed)));
        plugin.Dispose();
        await Task.WhenAll(tasks);
        Assert.Equal(20, executed);
    }

    [Fact]
    public async Task PostAfterDispose_ThrowsObjectDisposedException()
    {
        var plugin = new PluginThread();
        plugin.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => plugin.Post(() => { }));
        // Post<T> wirft synchron (beim Einstellen in die Queue), bevor ein Task entsteht.
        Assert.Throws<ObjectDisposedException>(() => { _ = plugin.Post(() => 1); });
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var plugin = new PluginThread();
        plugin.Dispose();
        plugin.Dispose();
    }

    [Fact]
    public async Task Dispose_FromPluginThread_DoesNotDeadlock()
    {
        var plugin = new PluginThread();
        var task = plugin.Post(() => plugin.Dispose());
        var completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10))) == task;
        Assert.True(completed, "Dispose aus einem Kommando heraus darf nicht blockieren.");
        await task;
        plugin.Dispose(); // idempotent, räumt vom Test-Thread aus auf
    }
}