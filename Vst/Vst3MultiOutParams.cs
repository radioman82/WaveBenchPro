using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace WaveBenchPro;

public static unsafe partial class Vst3MultiOutRenderer
{
    [GeneratedComInterface]
    [Guid("01263A18-ED07-4F6F-98C9-D3564686F9BA")]
    internal partial interface IParamValueQueue
    {
        [PreserveSig] uint GetParameterId();
        [PreserveSig] int GetPointCount();
        [PreserveSig] int GetPoint(int index, out int sampleOffset, out double value);
        [PreserveSig] int AddPoint(int sampleOffset, double value, out int index);
    }

    [GeneratedComClass]
    internal sealed partial class ParamValueQueue : IParamValueQueue
    {
        public uint ParamId;
        public int SampleOffset;
        public double Value;
        public int Count;

        public uint GetParameterId() => ParamId;
        public int GetPointCount() => Count;
        public int GetPoint(int index, out int sampleOffset, out double value)
        {
            if (index == 0 && Count > 0)
            {
                sampleOffset = SampleOffset;
                value = Value;
                return 0;
            }
            sampleOffset = 0;
            value = 0;
            return -1;
        }
        public int AddPoint(int sampleOffset, double value, out int index)
        {
            SampleOffset = sampleOffset;
            Value = value;
            Count = 1;
            index = 0;
            return 0;
        }
    }

    [GeneratedComClass]
    internal sealed partial class PendingParameterChanges : IParameterChanges, IDisposable
    {
        private readonly ConcurrentQueue<(uint Id, double Value)> pending = new();
        private readonly List<(ParamValueQueue Queue, IntPtr Unk, IntPtr Ptr)> activeSlots = new();
        private readonly StrategyBasedComWrappers cw;
        private readonly Guid iidQueue = new("01263A18-ED07-4F6F-98C9-D3564686F9BA");
        private int activeCount;
        private bool disposed;

        internal PendingParameterChanges(StrategyBasedComWrappers cw)
        {
            this.cw = cw;
        }

        public bool HasPending => !pending.IsEmpty;

        public void Enqueue(uint id, double valueNormalized)
        {
            pending.Enqueue((id, Math.Clamp(valueNormalized, 0.0, 1.0)));
        }

        /// <summary>
        /// Drains all queued GUI/controller edits into reusable IParamValueQueue slots
        /// before an IAudioProcessor::Process block. Last value per parameter wins.
        /// Must be called on the audio/render thread only.
        /// </summary>
        public int PrepareBlock()
        {
            activeCount = 0;
            if (pending.IsEmpty) return 0;

            var latest = new Dictionary<uint, double>();
            var order = new List<uint>();
            while (pending.TryDequeue(out var item))
            {
                if (!latest.ContainsKey(item.Id)) order.Add(item.Id);
                latest[item.Id] = item.Value;
            }

            foreach (var id in order)
            {
                if (activeCount >= activeSlots.Count)
                {
                    var q = new ParamValueQueue();
                    var unk = cw.GetOrCreateComInterfaceForObject(q, CreateComInterfaceFlags.None);
                    Marshal.QueryInterface(unk, in iidQueue, out var ptr);
                    activeSlots.Add((q, unk, ptr));
                }

                var slot = activeSlots[activeCount];
                slot.Queue.ParamId = id;
                slot.Queue.SampleOffset = 0;
                slot.Queue.Value = latest[id];
                slot.Queue.Count = 1;
                activeCount++;
            }

            return activeCount;
        }

        public void ClearBlock()
        {
            for (int i = 0; i < activeCount; i++)
                activeSlots[i].Queue.Count = 0;
            activeCount = 0;
        }

        public int GetParameterCount() => activeCount;

        public IntPtr GetParameterData(int index)
            => (uint)index < (uint)activeCount ? activeSlots[index].Ptr : IntPtr.Zero;

        public int AddParameterDataInternal(uint id, double value)
        {
            Enqueue(id, value);
            return 0;
        }

        public IntPtr AddParameterData(in uint id, out int index)
        {
            index = -1;
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var slot in activeSlots)
            {
                if (slot.Ptr != IntPtr.Zero) Vst3Com.Release(slot.Ptr);
                if (slot.Unk != IntPtr.Zero) Vst3Com.Release(slot.Unk);
            }
            activeSlots.Clear();
            activeCount = 0;
        }
    }
}