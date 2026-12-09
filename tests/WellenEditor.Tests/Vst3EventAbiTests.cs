using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class Vst3EventAbiTests
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int NativeGetEvent(IntPtr self, int index, IntPtr result);

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 15)]
    [InlineData(false, 0)]
    [InlineData(false, 15)]
    public void NativeEventListConsumerReadsNotesAndTheirDistinctOffPayload(bool on, int channel)
    {
        var list = new Vst3MultiOutRenderer.BlockEventList();
        list.Events.Add(Vst3MultiOutRenderer.VstMidiEvent.CreateNote(0, channel, 64, .5f, on, 99));
        var wrappers = new StrategyBasedComWrappers();
        var unknown = wrappers.GetOrCreateComInterfaceForObject(list, CreateComInterfaceFlags.None);
        var iid = typeof(Vst3MultiOutRenderer.IEventList).GUID;
        IntPtr events = IntPtr.Zero;
        var buffer = Marshal.AllocHGlobal(48);
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in iid, out events));
            var table = Marshal.ReadIntPtr(events);
            var get = Marshal.GetDelegateForFunctionPointer<NativeGetEvent>(Marshal.ReadIntPtr(table, 4 * IntPtr.Size));
            Assert.Equal(0, get(events, 0, buffer));
            Assert.Equal(on ? 0 : 1, Marshal.ReadInt16(buffer, 18));
            Assert.Equal(channel, Marshal.ReadInt16(buffer, 24));
            Assert.Equal(64, Marshal.ReadInt16(buffer, 26));
            Assert.Equal(.5f, BitConverter.Int32BitsToSingle(Marshal.ReadInt32(buffer, on ? 32 : 28)));
            Assert.Equal(99, Marshal.ReadInt32(buffer, on ? 40 : 32));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            if (events != IntPtr.Zero) Marshal.Release(events);
            Marshal.Release(unknown);
            GC.KeepAlive(list);
        }
    }

    // Independent Windows x64 SDK contract: Event's union starts at 24, not 20.
    // Pointer/double union members impose 8-byte alignment. See ivstevents.h.
    [Fact]
    public void EventReservesTheFullNativeUnion()
        => Assert.Equal(48, Marshal.SizeOf<Vst3MultiOutRenderer.VstMidiEvent>());

    [Fact]
    public void NativePluginReadsTheIntendedNoteOn()
    {
        var note = new Vst3MultiOutRenderer.VstMidiEvent
        { busIndex = 0, sampleOffset = 17, type = 0, channel = 3, pitch = 60, velocity = .75f, noteId = 123 };
        var memory = Marshal.AllocHGlobal(48);
        try
        {
            Marshal.Copy(new byte[48], 0, memory, 48);
            Marshal.StructureToPtr(note, memory, false);
            Assert.Equal(3, Marshal.ReadInt16(memory, 24));
            Assert.Equal(60, Marshal.ReadInt16(memory, 26));
            Assert.Equal(.75f, BitConverter.Int32BitsToSingle(Marshal.ReadInt32(memory, 32)));
            Assert.Equal(123, Marshal.ReadInt32(memory, 40));
        }
        finally { Marshal.FreeHGlobal(memory); }
    }
}
