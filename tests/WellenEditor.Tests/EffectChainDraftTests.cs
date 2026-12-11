using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class EffectChainDraftTests
{
    [Fact]
    public void OpeningEmptyDraftNeverAddsAnUnchosenDefaultEffect()
    { var draft = new EffectChainDraft([]); Assert.Empty(draft.Slots); Assert.Throws<ArgumentException>(() => draft.Add(new object())); Assert.Empty(draft.Slots); }
    [Fact]
    public void ChainCanBeBuiltReorderedAndRemovedWithoutChangingOriginalUntilApplied()
    {
        var original = new[] { new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings()) };
        var draft = new EffectChainDraft(original); draft.Add(NativeEffectKind.Compressor); draft.Add(NativeEffectKind.Equalizer);
        var eq = draft.Slots.Last(); draft.Move(eq.Id, 0); draft.Update(eq with { Enabled = false });
        Assert.Equal(NativeEffectKind.Equalizer, draft.Slots[0].Kind); Assert.False(draft.Slots[0].Enabled);
        draft.Remove(original[0].Id); Assert.Equal(2, draft.Slots.Count); Assert.Single(original); Assert.Equal(NativeEffectKind.Gain, original[0].Kind);
    }
}
