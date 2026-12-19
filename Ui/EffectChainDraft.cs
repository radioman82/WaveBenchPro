namespace WellenEditor;

internal sealed class EffectChainDraft
{
    private readonly List<TrackEffectSlot> slots;
    internal EffectChainDraft(IEnumerable<TrackEffectSlot> effects) => slots = effects.ToList();
    internal IReadOnlyList<TrackEffectSlot> Slots => slots;
    internal void Add(object choice)
    {
        slots.Add(choice switch
        {
            Vst3EffectDescriptor vst => TrackEffectSlot.ForVst(vst),
            NativeEffectKind kind => new TrackEffectSlot(Guid.NewGuid(), kind, EffectSettings.For(kind)),
            _ => throw new ArgumentException("Bitte einen Effekt auswählen.")
        });
    }
    internal void Remove(Guid id) => slots.RemoveAll(slot => slot.Id == id);
    internal void Update(TrackEffectSlot slot)
    { var index = slots.FindIndex(item => item.Id == slot.Id); if (index >= 0) slots[index] = slot; }
    internal void Move(Guid id, int index)
    {
        var old = slots.FindIndex(slot => slot.Id == id); if (old < 0) return;
        var slot = slots[old]; slots.RemoveAt(old); slots.Insert(Math.Clamp(index, 0, slots.Count), slot);
    }
}
