using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace WaveBenchPro;

public static unsafe partial class Vst3MultiOutRenderer
{
    [GeneratedComInterface, Guid("C3BF6EA2-3099-4752-9B6B-F9901EE33E9B")]
    internal partial interface IStateStream
    {
        [PreserveSig] int Read(IntPtr buffer, int bytes, IntPtr read);
        [PreserveSig] int Write(IntPtr buffer, int bytes, IntPtr written);
        [PreserveSig] int Seek(long offset, int mode, IntPtr position);
        [PreserveSig] int Tell(IntPtr position);
    }

    [GeneratedComInterface, Guid("04F9549E-E02F-4E6E-87E8-6A8747F4E17F")]
    internal partial interface IStateStreamSize
    {
        [PreserveSig] int GetStreamSize(out long size);
        [PreserveSig] int SetStreamSize(long size);
    }

    [GeneratedComClass]
    internal sealed partial class StateStream : IStateStream, IStateStreamSize, IDisposable
    {
        private readonly MemoryStream stream = new();
        private const long Limit = 256L * 1024 * 1024;
        internal StateStream(byte[]? initial = null)
        {
            if (initial is not null) { stream.Write(initial); stream.Position = 0; }
        }
        internal byte[] ToArray() => stream.ToArray();
        public int Read(IntPtr buffer, int bytes, IntPtr read)
        {
            if (read != IntPtr.Zero) Marshal.WriteInt32(read, 0);
            if (buffer == IntPtr.Zero || bytes < 0) return unchecked((int)0x80070057);
            var target = new Span<byte>((void*)buffer, bytes);
            var count = stream.Read(target); target[count..].Clear();
            if (read != IntPtr.Zero) Marshal.WriteInt32(read, count);
            return 0;
        }
        public int Write(IntPtr buffer, int bytes, IntPtr written)
        {
            if (written != IntPtr.Zero) Marshal.WriteInt32(written, 0);
            if (buffer == IntPtr.Zero || bytes < 0 || bytes > Limit - stream.Position) return unchecked((int)0x80070057);
            stream.Write(new ReadOnlySpan<byte>((void*)buffer, bytes));
            if (written != IntPtr.Zero) Marshal.WriteInt32(written, bytes);
            return 0;
        }
        public int Seek(long offset, int mode, IntPtr position)
        {
            if (mode < 0 || mode > 2) return unchecked((int)0x80070057);
            try
            {
                var origin = mode == 0 ? 0 : mode == 1 ? stream.Position : stream.Length;
                var target = checked(origin + offset);
                if (target < 0 || target > Limit) return unchecked((int)0x80070057);
                stream.Position = target;
                if (position != IntPtr.Zero) Marshal.WriteInt64(position, target);
                return 0;
            }
            catch (OverflowException) { return unchecked((int)0x80070057); }
        }
        public int Tell(IntPtr position) { if (position != IntPtr.Zero) Marshal.WriteInt64(position, stream.Position); return 0; }
        public int GetStreamSize(out long size) { size = stream.Length; return 0; }
        public int SetStreamSize(long size)
        {
            if (size < 0 || size > Limit) return unchecked((int)0x80070057);
            stream.SetLength(size); return 0;
        }
        public void Dispose() => stream.Dispose();
    }

    public sealed partial class MultiOutSession
    {
        // Same V3ST v1 envelope as NAudio.Vst3, so existing project storage stays compatible.
        public byte[] SaveState()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var component = TransferState(_compRaw, 13);
            var controller = _ctrlRaw != IntPtr.Zero ? TransferState(_ctrlRaw, 7, optional: true) : Array.Empty<byte>();
            return EncodeState(component, controller);
        }
        internal void SyncComponentStateToController()
        {
            if (_ctrlRaw == IntPtr.Zero || _ctrlRaw == _compRaw) return;
            var component = TransferState(_compRaw, 13);
            if (component.Length > 0)
                TransferState(_ctrlRaw, 5, component, optional: true);
        }
        public void LoadState(byte[] state)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var (component, controller) = DecodeState(state);
            // Callers restore before starting live processing; don't re-enable an idle processor.
            if (_procRaw != IntPtr.Zero) Vst3Com.ProcSetProcessing(_procRaw, 0);
            TransferState(_compRaw, 12, component);
            if (_ctrlRaw != IntPtr.Zero)
            {
                TransferState(_ctrlRaw, 5, component, optional: true);
                if (controller.Length > 0) TransferState(_ctrlRaw, 6, controller, optional: true);
            }
        }
        private byte[] TransferState(IntPtr owner, int slot, byte[]? data = null, bool optional = false)
        {
            using var stream = new StateStream(data);
            var unknown = _cw.GetOrCreateComInterfaceForObject(stream, CreateComInterfaceFlags.None);
            IntPtr pointer = IntPtr.Zero;
            try
            {
                var iid = typeof(IStateStream).GUID;
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in iid, out pointer));
                var table = *(IntPtr**)owner;
                var result = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)table[slot])(owner, pointer);
                if (result != 0 && result != 1)
                {
                    if (optional && result == unchecked((int)0x80004001)) return Array.Empty<byte>();
                    throw new InvalidOperationException($"VST3-Klangzustand konnte nicht übertragen werden (0x{result:X8}).");
                }
                return data is null ? stream.ToArray() : Array.Empty<byte>();
            }
            finally
            {
                if (pointer != IntPtr.Zero) Marshal.Release(pointer);
                Marshal.Release(unknown);
                GC.KeepAlive(stream);
            }
        }
    }

    internal static byte[] EncodeState(byte[] component, byte[] controller)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write("V3ST"u8); writer.Write(1);
        writer.Write(component.Length); writer.Write(component);
        writer.Write(controller.Length); writer.Write(controller);
        return buffer.ToArray();
    }
    internal static (byte[] Component, byte[] Controller) DecodeState(ReadOnlySpan<byte> state)
    {
        if (state.Length < 16 || !state[..4].SequenceEqual("V3ST"u8) || BitConverter.ToInt32(state[4..]) != 1)
            throw new ArgumentException("Ungültiger VST3-Klangzustand.", nameof(state));
        var compSize = BitConverter.ToInt32(state[8..]);
        if (compSize < 0 || compSize > state.Length - 16) throw new ArgumentException("VST3-Klangzustand ist unvollständig.", nameof(state));
        var ctrlSize = BitConverter.ToInt32(state[(12 + compSize)..]);
        if (ctrlSize < 0 || ctrlSize != state.Length - 16 - compSize) throw new ArgumentException("VST3-Klangzustand ist unvollständig.", nameof(state));
        return (state.Slice(12, compSize).ToArray(), state.Slice(16 + compSize, ctrlSize).ToArray());
    }
}