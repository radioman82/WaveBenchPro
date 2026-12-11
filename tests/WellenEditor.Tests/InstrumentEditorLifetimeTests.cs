using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class InstrumentEditorLifetimeTests
{
    [Fact]
    public void TrackIsStoppedBeforeEditorConstructionAndResumedOnlyAfterEditorCleanup()
    {
        var lifetime = new InstrumentEditorLifetime();
        var events = new List<string>();
        var scope = lifetime.Open(() =>
        {
            Assert.True(lifetime.IsOpen); // Automatic arming is already blocked during suspension.
            events.Add("join audio"); events.Add("save state"); events.Add("dispose track");
        }, () => { Assert.False(lifetime.IsOpen); events.Add("resume track"); });
        events.Add("construct editor");
        Assert.True(lifetime.IsOpen);
        Assert.DoesNotContain("resume track", events);
        events.Add("stop editor audio"); events.Add("dispose editor");
        scope.Dispose(); scope.Dispose();
        Assert.Equal(new[] { "join audio", "save state", "dispose track", "construct editor", "stop editor audio", "dispose editor", "resume track" }, events);
    }

    [Fact]
    public void FailedAudioStopPreventsEditorConstructionAndDoesNotResumeUnsafely()
    {
        var lifetime = new InstrumentEditorLifetime();
        var resumed = false;
        Assert.Throws<InvalidOperationException>(() => lifetime.Open(
            () => throw new InvalidOperationException("audio thread still running"), () => resumed = true));
        Assert.False(resumed); Assert.False(lifetime.IsOpen);
    }

    [Fact]
    public void ReentrantEditorRequestCannotConstructAnotherNativeInstance()
    {
        var lifetime = new InstrumentEditorLifetime();
        var nestedSuspend = false;
        using (lifetime.Open(() => { }, () => { }))
        {
            Assert.Throws<InvalidOperationException>(() => lifetime.Open(() => nestedSuspend = true, () => { }));
            Assert.False(nestedSuspend); Assert.True(lifetime.IsOpen);
        }
        Assert.False(lifetime.IsOpen);
    }
}
