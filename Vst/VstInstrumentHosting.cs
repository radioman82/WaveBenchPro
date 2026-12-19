using System.IO;

namespace WellenEditor;

internal static class VstInstrumentHosting
{
    // Reproduced with the installed Stage-73 V: the NAudio MIDI render path
    // crashes natively after its editor opens. The existing realtime bus host
    // handles the same editor/state/live sequence. Match the module rather than
    // track names, which the user can rename.
    internal static bool RequiresRealtimeBusHost(Vst3InstrumentDescriptor descriptor) =>
        string.Equals(Path.GetFileName(descriptor.Path.TrimEnd('\\', '/')), "Stage-73 V.vst3", StringComparison.OrdinalIgnoreCase);
}
