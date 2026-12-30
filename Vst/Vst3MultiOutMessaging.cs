using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace WaveBenchPro;

public static unsafe partial class Vst3MultiOutRenderer
{
    private static readonly Guid IidIMessage = new("936F033B-C6C0-47DB-BB08-82F813C1E613");
    private static readonly Guid IidIAttributeList = new("1E5F0AEB-CC7F-4533-A254-401138AD5EE4");

    [GeneratedComInterface]
    [Guid("936F033B-C6C0-47DB-BB08-82F813C1E613")]
    internal partial interface IMessage
    {
        [PreserveSig] IntPtr GetMessageId();
        [PreserveSig] void SetMessageId(IntPtr id);
        [PreserveSig] IntPtr GetAttributes();
    }

    [GeneratedComInterface]
    [Guid("1E5F0AEB-CC7F-4533-A254-401138AD5EE4")]
    internal partial interface IAttributeList
    {
        [PreserveSig] int SetInt(IntPtr id, long value);
        [PreserveSig] int GetInt(IntPtr id, out long value);
        [PreserveSig] int SetFloat(IntPtr id, double value);
        [PreserveSig] int GetFloat(IntPtr id, out double value);
        [PreserveSig] int SetString(IntPtr id, IntPtr value);
        [PreserveSig] int GetString(IntPtr id, IntPtr value, uint sizeInBytes);
        [PreserveSig] int SetBinary(IntPtr id, IntPtr data, uint sizeInBytes);
        [PreserveSig] int GetBinary(IntPtr id, out IntPtr data, out uint sizeInBytes);
    }

    [GeneratedComClass]
    internal sealed partial class VstAttributeList : IAttributeList
    {
        private readonly object gate = new();
        private readonly Dictionary<string, long> ints = new(StringComparer.Ordinal);
        private readonly Dictionary<string, double> floats = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> strings = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (IntPtr Ptr, uint Size)> binaries = new(StringComparer.Ordinal);

        private static string ReadKey(IntPtr id) => id == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringAnsi(id) ?? string.Empty);

        public int SetInt(IntPtr id, long value)
        {
            var key = ReadKey(id);
            lock (gate) ints[key] = value;
            return 0;
        }

        public int GetInt(IntPtr id, out long value)
        {
            var key = ReadKey(id);
            lock (gate)
            {
                if (ints.TryGetValue(key, out value)) return 0;
            }
            value = 0;
            return 1; // kResultFalse
        }

        public int SetFloat(IntPtr id, double value)
        {
            var key = ReadKey(id);
            lock (gate) floats[key] = value;
            return 0;
        }

        public int GetFloat(IntPtr id, out double value)
        {
            var key = ReadKey(id);
            lock (gate)
            {
                if (floats.TryGetValue(key, out value)) return 0;
            }
            value = 0;
            return 1;
        }

        public int SetString(IntPtr id, IntPtr value)
        {
            var key = ReadKey(id);
            var text = value == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringUni(value) ?? string.Empty);
            lock (gate) strings[key] = text;
            return 0;
        }

        public int GetString(IntPtr id, IntPtr value, uint sizeInBytes)
        {
            if (value == IntPtr.Zero || sizeInBytes < 2) return unchecked((int)0x80070057);
            var key = ReadKey(id);
            string? text;
            lock (gate)
            {
                if (!strings.TryGetValue(key, out text)) return 1;
            }
            int maxChars = (int)(sizeInBytes / 2) - 1;
            int copyChars = Math.Min(text.Length, maxChars);
            Marshal.Copy(text.ToCharArray(0, copyChars), 0, value, copyChars);
            Marshal.WriteInt16(value, copyChars * 2, 0);
            return 0;
        }

        public int SetBinary(IntPtr id, IntPtr data, uint sizeInBytes)
        {
            var key = ReadKey(id);
            IntPtr copy = IntPtr.Zero;
            if (data != IntPtr.Zero && sizeInBytes > 0)
            {
                copy = Marshal.AllocHGlobal((int)sizeInBytes);
                Buffer.MemoryCopy((void*)data, (void*)copy, sizeInBytes, sizeInBytes);
            }
            lock (gate)
            {
                if (binaries.TryGetValue(key, out var old) && old.Ptr != IntPtr.Zero)
                    Marshal.FreeHGlobal(old.Ptr);
                binaries[key] = (copy, sizeInBytes);
            }
            return 0;
        }

        public int GetBinary(IntPtr id, out IntPtr data, out uint sizeInBytes)
        {
            var key = ReadKey(id);
            lock (gate)
            {
                if (binaries.TryGetValue(key, out var entry))
                {
                    data = entry.Ptr;
                    sizeInBytes = entry.Size;
                    return 0;
                }
            }
            data = IntPtr.Zero;
            sizeInBytes = 0;
            return 1;
        }

        ~VstAttributeList()
        {
            foreach (var entry in binaries.Values)
            {
                if (entry.Ptr != IntPtr.Zero)
                    Marshal.FreeHGlobal(entry.Ptr);
            }
            binaries.Clear();
        }
    }

    [GeneratedComClass]
    internal sealed partial class VstMessage : IMessage
    {
        private readonly object gate = new();
        private readonly VstAttributeList attributes = new();
        private readonly IntPtr attributesPtr;
        private IntPtr messageIdPtr;

        internal VstMessage(StrategyBasedComWrappers cw)
        {
            var unk = cw.GetOrCreateComInterfaceForObject(attributes, CreateComInterfaceFlags.None);
            var iid = IidIAttributeList;
            Marshal.QueryInterface(unk, in iid, out attributesPtr);
            Vst3Com.Release(unk);
        }

        public IntPtr GetMessageId()
        {
            lock (gate) return messageIdPtr;
        }

        public void SetMessageId(IntPtr id)
        {
            var text = id == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(id);
            var next = text is null ? IntPtr.Zero : Marshal.StringToHGlobalAnsi(text);
            lock (gate)
            {
                if (messageIdPtr != IntPtr.Zero) Marshal.FreeHGlobal(messageIdPtr);
                messageIdPtr = next;
            }
        }

        public IntPtr GetAttributes() => attributesPtr;

        ~VstMessage()
        {
            if (messageIdPtr != IntPtr.Zero) Marshal.FreeHGlobal(messageIdPtr);
            if (attributesPtr != IntPtr.Zero) Vst3Com.Release(attributesPtr);
        }
    }
}