using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;

namespace WaveBenchPro;

/// <summary>
/// Minimaler VST3-Multi-Output-Bus-Renderer für Drum- und Multi-Out-Instrumente
/// (z. B. DrumComputer mit 10 Output-Bussen oder MT-PowerDrumKit mit 8 Output-Bussen),
/// die von NAudio.Vst3 mit nur 1 Stereo-Ausgangsbus abgelehnt werden oder abstürzen.
/// </summary>
public static unsafe partial class Vst3MultiOutRenderer
{
    public sealed record MultiOutInfo(int AudioOutputBuses, int EventInputBuses, IReadOnlyList<string> BusNames);

    public static bool IsMultiOutBusError(Exception ex)
    {
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            var msg = cur.Message ?? "";
            if (msg.Contains("rejected stereo", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("busCount", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("SetBusArrangements", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, MultiOutInfo> InspectCache = new(StringComparer.OrdinalIgnoreCase);

    public static MultiOutInfo Inspect(string vst3Path, string? classId)
    {
        var key = $"{vst3Path}|{classId ?? string.Empty}";
        return InspectCache.GetOrAdd(key, _ =>
        {
            using var session = OpenSession(vst3Path, classId);
            return new MultiOutInfo(session.OutBusCount, session.EventInBusCount, session.BusNames);
        });
    }

    public static MultiOutSession OpenSession(string vst3Path, string? classId)
        => MultiOutSession.Open(vst3Path, classId);

    public static float[] RenderNotes(
        string vst3Path,
        string? classId,
        int sampleRate,
        double bpm,
        IReadOnlyList<MidiNoteEvent> notes,
        float totalDurationSeconds)
    {
        using var session = OpenSession(vst3Path, classId);
        return session.Render(sampleRate, bpm, notes, totalDurationSeconds);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ViewRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PClassInfo
    {
        public fixed byte cid[16];
        public int cardinality;
        public fixed byte category[64];
        public fixed byte name[64];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BusInfo
    {
        public int mediaType;
        public int direction;
        public int channelCount;
        public fixed ushort name[128];
        public int busType;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessSetup
    {
        public int processMode;
        public int symbolicSampleSize;
        public int maxSamplesPerBlock;
        public double sampleRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioBusBuffers
    {
        public int numChannels;
        public ulong silenceFlags;
        public float** channelBuffers32;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessData
    {
        public int processMode;
        public int symbolicSampleSize;
        public int numSamples;
        public int numInputs;
        public int numOutputs;
        public AudioBusBuffers* inputs;
        public AudioBusBuffers* outputs;
        public IntPtr inputParameterChanges;
        public IntPtr outputParameterChanges;
        public IntPtr inputEvents;
        public IntPtr outputEvents;
        public IntPtr processContext;
    }

    // Windows x64 VST3 Event: the pointer-bearing union is aligned to byte 24.
    // NoteOff has a different payload layout from NoteOn (ivstevents.h).
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    internal struct VstMidiEvent
    {
        [FieldOffset(0)] public int busIndex;
        [FieldOffset(4)] public int sampleOffset;
        [FieldOffset(8)] public double ppqPosition;
        [FieldOffset(16)] public ushort flags;
        [FieldOffset(18)] public ushort type; // 0 = NoteOn, 1 = NoteOff
        [FieldOffset(24)] public short channel;
        [FieldOffset(26)] public short pitch;
        [FieldOffset(28)] public float tuning;
        [FieldOffset(32)] public float velocity;
        [FieldOffset(36)] public int length;
        [FieldOffset(40)] public int noteId;
        [FieldOffset(28)] public float offVelocity;
        [FieldOffset(32)] public int offNoteId;
        [FieldOffset(36)] public float offTuning;

        internal static VstMidiEvent CreateNote(int bus, int channel, int pitch, float velocity,
            bool on, int noteId, int offset = 0, double ppq = 0, bool live = false)
        {
            var result = new VstMidiEvent
            {
                busIndex = bus,
                sampleOffset = offset,
                ppqPosition = ppq,
                flags = (ushort)(live ? 1 : 0),
                type = (ushort)(on ? 0 : 1),
                channel = (short)Math.Clamp(channel, 0, 15),
                pitch = (short)Math.Clamp(pitch, 0, 127)
            };
            if (on) { result.velocity = Math.Clamp(velocity, 0, 1); result.noteId = noteId; }
            else { result.offVelocity = Math.Clamp(velocity, 0, 1); result.offNoteId = noteId; }
            return result;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessContext
    {
        public uint state;
        public double sampleRate;
        public long projectTimeSamples;
        public long systemTime;
        public long continousTimeSamples;
        public double projectTimeMusic;
        public double barPositionMusic;
        public double cycleStartMusic;
        public double cycleEndMusic;
        public double tempo;
        public int timeSigNumerator;
        public int timeSigDenominator;
        public int chord;
        public int smpteOffsetSubframes;
        public long frameRate;
        public int samplesToNextClock;
    }

    [GeneratedComInterface]
    [Guid("7A4D811C-5211-4A1F-AED9-D2EE0B43BF9F")]
    internal partial interface IPluginFactory
    {
        [PreserveSig] int GetFactoryInfo(IntPtr info);
        [PreserveSig] int CountClasses();
        [PreserveSig] int GetClassInfo(int index, out PClassInfo info);
        [PreserveSig] int CreateInstance(in Guid cid, in Guid iid, out IntPtr obj);
    }

    [GeneratedComInterface]
    [Guid("22888DDB-156E-45AE-8358-B34808190625")]
    internal partial interface IPluginBase
    {
        [PreserveSig] int Initialize(IntPtr context);
        [PreserveSig] int Terminate();
    }

    [GeneratedComInterface]
    [Guid("E831FF31-F2D5-4301-928E-BBEE25697802")]
    internal partial interface IComponent : IPluginBase
    {
        [PreserveSig] int GetControllerClassId(out Guid classId);
        [PreserveSig] int SetIoMode(int mode);
        [PreserveSig] int GetBusCount(int type, int dir);
        [PreserveSig] int GetBusInfo(int type, int dir, int index, out BusInfo bus);
        [PreserveSig] int GetRoutingInfo(IntPtr inInfo, IntPtr outInfo);
        [PreserveSig] int ActivateBus(int type, int dir, int index, byte state);
        [PreserveSig] int SetActive(byte state);
        [PreserveSig] int SetState(IntPtr state);
        [PreserveSig] int GetState(IntPtr state);
    }

    [GeneratedComInterface]
    [Guid("42043F99-B7DA-453C-A569-E79D9AAEC33D")]
    internal partial interface IAudioProcessor
    {
        [PreserveSig] int SetBusArrangements(ulong* inputs, int numIns, ulong* outputs, int numOuts);
        [PreserveSig] int GetBusArrangement(int dir, int index, out ulong arr);
        [PreserveSig] int CanProcessSampleSize(int symbolicSampleSize);
        [PreserveSig] uint GetLatencySamples();
        [PreserveSig] int SetupProcessing(ref ProcessSetup setup);
        [PreserveSig] int SetProcessing(byte state);
        [PreserveSig] int Process(ref ProcessData data);
        [PreserveSig] uint GetTailSamples();
    }

    [GeneratedComInterface]
    [Guid("58E595CC-DB2D-4969-8B6A-AF8C36A664E5")]
    internal partial interface IHostApplication
    {
        [PreserveSig] int GetName(IntPtr name);
        [PreserveSig] int CreateInstance(in Guid cid, in Guid iid, out IntPtr obj);
    }

    [GeneratedComClass]
    internal sealed partial class HostApp : IHostApplication
    {
        private readonly StrategyBasedComWrappers cw;
        internal HostApp(StrategyBasedComWrappers cw)
        {
            this.cw = cw;
        }
        public int GetName(IntPtr name)
        {
            var s = "WaveBenchPro\0".ToCharArray();
            Marshal.Copy(s, 0, name, s.Length);
            return 0;
        }
        public int CreateInstance(in Guid cid, in Guid iid, out IntPtr obj)
        {
            object? created = null;
            if (cid == IidIMessage || iid == IidIMessage)
                created = new VstMessage(cw);
            else if (cid == IidIAttributeList || iid == IidIAttributeList)
                created = new VstAttributeList();

            if (created is not null)
            {
                var unk = cw.GetOrCreateComInterfaceForObject(created, CreateComInterfaceFlags.None);
                var targetIid = iid;
                int hr = Marshal.QueryInterface(unk, in targetIid, out obj);
                Vst3Com.Release(unk);
                return hr;
            }
            obj = IntPtr.Zero;
            return unchecked((int)0x80004002);
        }
    }

    [GeneratedComInterface]
    [Guid("3A2C4214-3463-49FE-B2C4-F397B9695A44")]
    internal partial interface IEventList
    {
        [PreserveSig] int GetEventCount();
        [PreserveSig] int GetEvent(int index, out VstMidiEvent e);
        [PreserveSig] int AddEvent(in VstMidiEvent e);
    }

    [GeneratedComClass]
    internal sealed partial class BlockEventList : IEventList
    {
        public readonly List<VstMidiEvent> Events = new();
        public int GetEventCount() => Events.Count;
        public int GetEvent(int index, out VstMidiEvent e)
        {
            if ((uint)index < (uint)Events.Count) { e = Events[index]; return 0; }
            e = default;
            return -1;
        }
        public int AddEvent(in VstMidiEvent e) => 0;
    }

    [GeneratedComInterface]
    [Guid("A4779663-0BB6-4A56-B443-84A8466FEB9D")]
    internal partial interface IParameterChanges
    {
        [PreserveSig] int GetParameterCount();
        [PreserveSig] IntPtr GetParameterData(int index);
        [PreserveSig] IntPtr AddParameterData(in uint id, out int index);
    }

    [GeneratedComClass]
    internal sealed partial class EmptyParamChanges : IParameterChanges
    {
        public int GetParameterCount() => 0;
        public IntPtr GetParameterData(int index) => IntPtr.Zero;
        public IntPtr AddParameterData(in uint id, out int index) { index = -1; return IntPtr.Zero; }
    }

    [GeneratedComInterface]
    [Guid("93A0BEA3-0BD0-45DB-8E89-0B0CC1E46AC6")]
    internal partial interface IComponentHandler
    {
        [PreserveSig] int BeginEdit(uint id);
        [PreserveSig] int PerformEdit(uint id, double valueNormalized);
        [PreserveSig] int EndEdit(uint id);
        [PreserveSig] int RestartComponent(int flags);
    }

    [GeneratedComClass]
    internal sealed partial class ComponentHandler : IComponentHandler
    {
        private readonly PendingParameterChanges? paramChanges;
        internal ComponentHandler(PendingParameterChanges? paramChanges = null)
        {
            this.paramChanges = paramChanges;
        }
        public int BeginEdit(uint id) => 0;
        public int PerformEdit(uint id, double valueNormalized)
        {
            paramChanges?.Enqueue(id, valueNormalized);
            return 0;
        }
        public int EndEdit(uint id) => 0;
        public int RestartComponent(int flags) => 0;
    }

    [GeneratedComInterface]
    [Guid("DCD7BBE3-7742-448D-A874-AACC979C759E")]
    internal partial interface IEditController : IPluginBase
    {
        [PreserveSig] int SetComponentState(IntPtr state);
        [PreserveSig] int SetState(IntPtr state);
        [PreserveSig] int GetState(IntPtr state);
        [PreserveSig] int GetParameterCount();
        [PreserveSig] int GetParameterInfo(int paramIndex, IntPtr info);
        [PreserveSig] int GetParamStringByValue(uint id, double valueNormalized, IntPtr string128);
        [PreserveSig] int GetParamValueByString(uint id, IntPtr stringPtr, out double valueNormalized);
        [PreserveSig] double NormalizedParamToPlain(uint id, double valueNormalized);
        [PreserveSig] double PlainParamToNormalized(uint id, double plainValue);
        [PreserveSig] double GetParamNormalized(uint id);
        [PreserveSig] int SetParamNormalized(uint id, double value);
        [PreserveSig] int SetComponentHandler(IntPtr handler);
        [PreserveSig] IntPtr CreateView(IntPtr name);
    }

    [GeneratedComInterface]
    [Guid("5BC32507-D060-49EA-A615-1B522B755B29")]
    internal partial interface IPlugView
    {
        [PreserveSig] int IsPlatformTypeSupported(IntPtr type);
        [PreserveSig] int Attached(IntPtr parent, IntPtr type);
        [PreserveSig] int Removed();
        [PreserveSig] int OnWheel(float distance);
        [PreserveSig] int OnKeyDown(ushort key, short keyCode, short modifiers);
        [PreserveSig] int OnKeyUp(ushort key, short keyCode, short modifiers);
        [PreserveSig] int GetSize(out ViewRect size);
        [PreserveSig] int OnSize(ref ViewRect newSize);
        [PreserveSig] int OnFocus(byte state);
        [PreserveSig] int SetFrame(IntPtr frame);
        [PreserveSig] int CanResize();
        [PreserveSig] int CheckSizeConstraint(ref ViewRect rect);
    }

    [GeneratedComInterface]
    [Guid("367FAF01-AFA9-4693-8D4D-A2A0ED0882A3")]
    internal partial interface IPlugFrame
    {
        [PreserveSig] int ResizeView(IntPtr view, ref ViewRect newSize);
    }

    [GeneratedComClass]
    internal sealed partial class PlugFrame : IPlugFrame
    {
        public int ResizeView(IntPtr view, ref ViewRect newSize) => 0;
    }

    [GeneratedComInterface]
    [Guid("70A4156F-6E6E-4026-9891-48BFAA60D8D1")]
    internal partial interface IConnectionPoint
    {
        [PreserveSig] int Connect(IntPtr other);
        [PreserveSig] int Disconnect(IntPtr other);
        [PreserveSig] int Notify(IntPtr message);
    }

    internal static unsafe class Vst3Com
    {
        private static void* Slot(IntPtr obj, int index) => (*(void***)obj)[index];

        public static IntPtr QueryInterface(IntPtr obj, in Guid iid)
        {
            if (obj == IntPtr.Zero) return IntPtr.Zero;
            fixed (Guid* pIid = &iid)
            {
                IntPtr res = IntPtr.Zero;
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(obj, 0))(obj, pIid, &res);
                return hr == 0 ? res : IntPtr.Zero;
            }
        }

        public static int Release(IntPtr obj)
            => obj == IntPtr.Zero ? 0 : ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(obj, 2))(obj);

        public static int FactoryCountClasses(IntPtr factory)
            => ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(factory, 4))(factory);

        public static int FactoryGetClassInfo(IntPtr factory, int index, out PClassInfo info)
        {
            fixed (PClassInfo* p = &info)
                return ((delegate* unmanaged[Stdcall]<IntPtr, int, PClassInfo*, int>)Slot(factory, 5))(factory, index, p);
        }

        public static int FactoryCreateInstance(IntPtr factory, in Guid cid, in Guid iid, out IntPtr obj)
        {
            fixed (Guid* pCid = &cid)
            fixed (Guid* pIid = &iid)
            fixed (IntPtr* pObj = &obj)
                return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, IntPtr*, int>)Slot(factory, 6))(factory, pCid, pIid, pObj);
        }

        public static int PluginInitialize(IntPtr p, IntPtr ctx)
            => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(p, 3))(p, ctx);

        public static int PluginTerminate(IntPtr p)
            => ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(p, 4))(p);

        public static int CompGetControllerClassId(IntPtr comp, out Guid classId)
        {
            fixed (Guid* p = &classId)
                return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, int>)Slot(comp, 5))(comp, p);
        }

        public static int CompGetBusCount(IntPtr comp, int type, int dir)
            => ((delegate* unmanaged[Stdcall]<IntPtr, int, int, int>)Slot(comp, 7))(comp, type, dir);

        public static int CompGetBusInfo(IntPtr comp, int type, int dir, int index, out BusInfo bus)
        {
            fixed (BusInfo* p = &bus)
                return ((delegate* unmanaged[Stdcall]<IntPtr, int, int, int, BusInfo*, int>)Slot(comp, 8))(comp, type, dir, index, p);
        }

        public static int CompActivateBus(IntPtr comp, int type, int dir, int index, byte state)
            => ((delegate* unmanaged[Stdcall]<IntPtr, int, int, int, byte, int>)Slot(comp, 10))(comp, type, dir, index, state);

        public static int CompSetActive(IntPtr comp, byte state)
            => ((delegate* unmanaged[Stdcall]<IntPtr, byte, int>)Slot(comp, 11))(comp, state);

        public static int ProcSetBusArrangements(IntPtr proc, ulong* inputs, int numIns, ulong* outputs, int numOuts)
            => ((delegate* unmanaged[Stdcall]<IntPtr, ulong*, int, ulong*, int, int>)Slot(proc, 3))(proc, inputs, numIns, outputs, numOuts);

        public static int ProcSetupProcessing(IntPtr proc, ref ProcessSetup setup)
        {
            fixed (ProcessSetup* p = &setup)
                return ((delegate* unmanaged[Stdcall]<IntPtr, ProcessSetup*, int>)Slot(proc, 7))(proc, p);
        }

        public static int ProcSetProcessing(IntPtr proc, byte state)
            => ((delegate* unmanaged[Stdcall]<IntPtr, byte, int>)Slot(proc, 8))(proc, state);

        public static int ProcProcess(IntPtr proc, ref ProcessData data)
        {
            fixed (ProcessData* p = &data)
                return ((delegate* unmanaged[Stdcall]<IntPtr, ProcessData*, int>)Slot(proc, 9))(proc, p);
        }

        public static int CtrlSetParamNormalized(IntPtr ctrl, uint id, double value)
            => ((delegate* unmanaged[Stdcall]<IntPtr, uint, double, int>)Slot(ctrl, 15))(ctrl, id, value);

        public static int CtrlSetComponentHandler(IntPtr ctrl, IntPtr handler)
            => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(ctrl, 16))(ctrl, handler);

        public static IntPtr CtrlCreateView(IntPtr ctrl, IntPtr name)
            => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr>)Slot(ctrl, 17))(ctrl, name);

        public static int ViewAttached(IntPtr view, IntPtr hwnd, IntPtr type)
            => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)Slot(view, 4))(view, hwnd, type);

        public static int ViewRemoved(IntPtr view)
            => ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(view, 5))(view);

        public static int ViewGetSize(IntPtr view, out ViewRect rect)
        {
            fixed (ViewRect* p = &rect)
                return ((delegate* unmanaged[Stdcall]<IntPtr, ViewRect*, int>)Slot(view, 9))(view, p);
        }

        public static int ViewSetFrame(IntPtr view, IntPtr frame)
            => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(view, 12))(view, frame);

        public static int CpConnect(IntPtr cp, IntPtr other)
            => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(cp, 3))(cp, other);

        public static int CpDisconnect(IntPtr cp, IntPtr other)
            => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(cp, 4))(cp, other);
    }

    public sealed partial class MultiOutSession : IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr hModule);
#pragma warning disable CA2101 // Marshalling is explicit: LPStr (ANSI) is required by GetProcAddress.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, [MarshalAs(UnmanagedType.LPStr)] string procName);
#pragma warning restore CA2101
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr GetPluginFactoryDelegate();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate byte InitDllDelegate();

        // Per-key lazy loading: native LoadLibrary runs under the Lazy's own lock, so
        // different plugins load concurrently and the Windows loader lock is never held
        // under a process-wide gate. Failed loads are evicted so a later open retries.
        private static readonly ConcurrentDictionary<string, Lazy<IntPtr>> LoadedModules = new(StringComparer.OrdinalIgnoreCase);

        private static IntPtr LoadModule(string vst3Path)
        {
            var lazy = LoadedModules.GetOrAdd(vst3Path, path => new Lazy<IntPtr>(() => LoadModuleCore(path), LazyThreadSafetyMode.ExecutionAndPublication));
            try { return lazy.Value; }
            catch { LoadedModules.TryRemove(new KeyValuePair<string, Lazy<IntPtr>>(vst3Path, lazy)); throw; }
        }

        private static IntPtr LoadModuleCore(string vst3Path)
        {
            var mod = LoadLibrary(vst3Path);
            if (mod == IntPtr.Zero) throw new DllNotFoundException($"VST3 konnte nicht geladen werden: {vst3Path}");
            var initPtr = GetProcAddress(mod, "InitDll");
            if (initPtr != IntPtr.Zero) Marshal.GetDelegateForFunctionPointer<InitDllDelegate>(initPtr)();
            return mod;
        }

        private IntPtr _module;
        private IntPtr _factoryRaw;
        private IntPtr _compRaw;
        private IntPtr _procRaw;
        private IntPtr _ctrlRaw;
        private IntPtr _viewRaw;
        private IntPtr _compCpRaw;
        private IntPtr _ctrlCpRaw;
        private readonly HostApp _host;
        private readonly ComponentHandler? _compHandler;
        private readonly PendingParameterChanges _paramChanges;
        private bool _viewAttached;
        private bool _disposed;
        private readonly StrategyBasedComWrappers _cw;
        private readonly ulong[] _outArrs;
        private readonly ulong[] _inArrs;

        public int OutBusCount { get; }
        public int InBusCount { get; }
        public int EventInBusCount { get; }
        public IReadOnlyList<string> BusNames { get; }
        public bool HasView => _viewRaw != IntPtr.Zero;

        internal void EnqueueParameterChange(uint paramId, double valueNormalized)
            => _paramChanges.Enqueue(paramId, valueNormalized);

        internal void SetParameterFromHost(uint paramId, double valueNormalized)
        {
            var clamped = Math.Clamp(valueNormalized, 0.0, 1.0);
            if (_ctrlRaw != IntPtr.Zero)
                Vst3Com.CtrlSetParamNormalized(_ctrlRaw, paramId, clamped);
            _paramChanges.Enqueue(paramId, clamped);
        }

        private MultiOutSession(
            IntPtr module, IntPtr factoryRaw, IntPtr compRaw, IntPtr procRaw, IntPtr ctrlRaw, IntPtr viewRaw,
            IntPtr compCpRaw, IntPtr ctrlCpRaw, HostApp host, ComponentHandler? compHandler,
            PendingParameterChanges paramChanges, StrategyBasedComWrappers cw,
            int outBuses, int inBuses, int evInBuses, IReadOnlyList<string> busNames, ulong[] outArrs, ulong[] inArrs)
        {
            _module = module;
            _factoryRaw = factoryRaw;
            _compRaw = compRaw;
            _procRaw = procRaw;
            _ctrlRaw = ctrlRaw;
            _viewRaw = viewRaw;
            _compCpRaw = compCpRaw;
            _ctrlCpRaw = ctrlCpRaw;
            _host = host;
            _compHandler = compHandler;
            _paramChanges = paramChanges;
            _cw = cw;
            OutBusCount = outBuses;
            InBusCount = inBuses;
            EventInBusCount = evInBuses;
            BusNames = busNames;
            _outArrs = outArrs;
            _inArrs = inArrs;
        }

        public (int Width, int Height) GetViewSize()
        {
            if (_viewRaw != IntPtr.Zero && Vst3Com.ViewGetSize(_viewRaw, out var rect) == 0 && rect.Width > 0 && rect.Height > 0)
                return (rect.Width, rect.Height);
            return (800, 600);
        }

        private PlugFrame? _plugFrame;

        public void AttachView(IntPtr hwnd)
        {
            if (_viewRaw == IntPtr.Zero || hwnd == IntPtr.Zero) return;
            var typePtr = Marshal.StringToHGlobalAnsi("HWND");
            try
            {
                _plugFrame = new PlugFrame();
                var pfUnk = _cw.GetOrCreateComInterfaceForObject(_plugFrame, CreateComInterfaceFlags.None);
                var iidPf = new Guid("367FAF01-AFA9-4693-8D4D-A2A0ED0882A3");
                var pfPtr = Vst3Com.QueryInterface(pfUnk, in iidPf);
                Vst3Com.Release(pfUnk);
                if (pfPtr != IntPtr.Zero)
                {
                    try { Vst3Com.ViewSetFrame(_viewRaw, pfPtr); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.AttachView.SetFrame"); }
                    Vst3Com.Release(pfPtr);
                }
                if (Vst3Com.ViewAttached(_viewRaw, hwnd, typePtr) == 0)
                    _viewAttached = true;
            }
            finally
            {
                Marshal.FreeHGlobal(typePtr);
            }
        }

        public void DetachView()
        {
            if (_viewRaw != IntPtr.Zero && _viewAttached)
            {
                try { Vst3Com.ViewRemoved(_viewRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.DetachView.Removed"); }
                try { Vst3Com.ViewSetFrame(_viewRaw, IntPtr.Zero); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.DetachView.SetFrameNull"); }
                _viewAttached = false;
            }
            _plugFrame = null;
        }

        public static MultiOutSession Open(string vst3Path, string? classId)
        {
            var mod = LoadModule(vst3Path);

            var facPtr = GetProcAddress(mod, "GetPluginFactory");
            if (facPtr == IntPtr.Zero) throw new EntryPointNotFoundException("GetPluginFactory nicht gefunden.");

            var factoryRaw = Marshal.GetDelegateForFunctionPointer<GetPluginFactoryDelegate>(facPtr)();
            if (factoryRaw == IntPtr.Zero) throw new InvalidOperationException("GetPluginFactory gab NULL zurück.");
            var cw = new StrategyBasedComWrappers();

            Guid? targetCid = null;
            int count = Vst3Com.FactoryCountClasses(factoryRaw);
            for (int i = 0; i < count; i++)
            {
                Vst3Com.FactoryGetClassInfo(factoryRaw, i, out var info);
                string cat = Marshal.PtrToStringAnsi((IntPtr)info.category) ?? "";
                if (cat != "Audio Module Class") continue;
                var cidBytes = new byte[16];
                Marshal.Copy((IntPtr)info.cid, cidBytes, 0, 16);
                var g = new Guid(cidBytes);
                if (string.IsNullOrWhiteSpace(classId) || string.Equals(g.ToString("N"), classId.Replace("-", ""), StringComparison.OrdinalIgnoreCase))
                {
                    targetCid = g;
                    break;
                }
                targetCid ??= g;
            }
            if (!targetCid.HasValue)
            {
                Vst3Com.Release(factoryRaw);
                throw new InvalidOperationException("Keine Audio Module Class im VST3 gefunden.");
            }

            var cid = targetCid.Value;
            var iidComp = new Guid("E831FF31-F2D5-4301-928E-BBEE25697802");
            int hr = Vst3Com.FactoryCreateInstance(factoryRaw, in cid, in iidComp, out var compRaw);
            if (hr != 0 || compRaw == IntPtr.Zero)
            {
                Vst3Com.Release(factoryRaw);
                throw new InvalidOperationException($"CreateInstance fehlgeschlagen: 0x{hr:X8}");
            }

            var host = new HostApp(cw);
            var hostUnk = cw.GetOrCreateComInterfaceForObject(host, CreateComInterfaceFlags.None);
            var iidHost = new Guid("58E595CC-DB2D-4969-8B6A-AF8C36A664E5");
            var hostPtr = Vst3Com.QueryInterface(hostUnk, in iidHost);
            Vst3Com.Release(hostUnk);
            Vst3Com.PluginInitialize(compRaw, hostPtr);

            IntPtr ctrlRaw = IntPtr.Zero;
            var iidCtrl = new Guid("DCD7BBE3-7742-448D-A874-AACC979C759E");
            Vst3Com.CompGetControllerClassId(compRaw, out var ctrlCid);
            if (ctrlCid != Guid.Empty && ctrlCid != cid)
            {
                if (Vst3Com.FactoryCreateInstance(factoryRaw, in ctrlCid, in iidCtrl, out ctrlRaw) == 0 && ctrlRaw != IntPtr.Zero)
                    Vst3Com.PluginInitialize(ctrlRaw, hostPtr);
            }
            else
            {
                ctrlRaw = Vst3Com.QueryInterface(compRaw, in iidCtrl);
            }
            if (hostPtr != IntPtr.Zero) Vst3Com.Release(hostPtr);

            IntPtr compCpRaw = IntPtr.Zero;
            IntPtr ctrlCpRaw = IntPtr.Zero;
            if (ctrlRaw != IntPtr.Zero && ctrlRaw != compRaw)
            {
                var iidCp = new Guid("70A4156F-6E6E-4026-9891-48BFAA60D8D1");
                compCpRaw = Vst3Com.QueryInterface(compRaw, in iidCp);
                ctrlCpRaw = Vst3Com.QueryInterface(ctrlRaw, in iidCp);
                if (compCpRaw != IntPtr.Zero && ctrlCpRaw != IntPtr.Zero)
                {
                    Vst3Com.CpConnect(compCpRaw, ctrlCpRaw);
                    Vst3Com.CpConnect(ctrlCpRaw, compCpRaw);
                }
            }

            int inBuses = Math.Max(0, Vst3Com.CompGetBusCount(compRaw, 0, 0));
            int outBuses = Math.Max(1, Vst3Com.CompGetBusCount(compRaw, 0, 1));
            int evInBuses = Vst3Com.CompGetBusCount(compRaw, 1, 0);
            var inArrs = new ulong[inBuses];
            for (int b = 0; b < inBuses; b++)
            {
                Vst3Com.CompGetBusInfo(compRaw, 0, 0, b, out var bi);
                inArrs[b] = bi.channelCount == 1 ? 1UL : 3UL;
            }
            var outArrs = new ulong[outBuses];
            var names = new List<string>(outBuses);
            for (int b = 0; b < outBuses; b++)
            {
                Vst3Com.CompGetBusInfo(compRaw, 0, 1, b, out var bi);
                outArrs[b] = bi.channelCount == 1 ? 1UL : 3UL;
                names.Add(Marshal.PtrToStringUni((IntPtr)bi.name) ?? $"Bus {b + 1}");
            }

            var iidProc = new Guid("42043F99-B7DA-453C-A569-E79D9AAEC33D");
            var procRaw = Vst3Com.QueryInterface(compRaw, in iidProc);
            if (procRaw != IntPtr.Zero)
            {
                fixed (ulong* pInInit = inArrs)
                fixed (ulong* pOutInit = outArrs)
                {
                    Vst3Com.ProcSetBusArrangements(procRaw, inBuses > 0 ? pInInit : null, inBuses, pOutInit, outBuses);
                }
                for (int b = 0; b < inBuses; b++) Vst3Com.CompActivateBus(compRaw, 0, 0, b, 1);
                for (int b = 0; b < outBuses; b++) Vst3Com.CompActivateBus(compRaw, 0, 1, b, 1);
                for (int eb = 0; eb < evInBuses; eb++) Vst3Com.CompActivateBus(compRaw, 1, 0, eb, 1);
                var setupInit = new ProcessSetup { processMode = 0, symbolicSampleSize = 0, maxSamplesPerBlock = 512, sampleRate = 44100 };
                Vst3Com.ProcSetupProcessing(procRaw, ref setupInit);
                Vst3Com.CompSetActive(compRaw, 1);
            }

            IntPtr viewRaw = IntPtr.Zero;
            var paramChanges = new PendingParameterChanges(cw);
            ComponentHandler? compHandler = null;
            if (ctrlRaw != IntPtr.Zero)
            {
                compHandler = new ComponentHandler(paramChanges);
                var chUnk = cw.GetOrCreateComInterfaceForObject(compHandler, CreateComInterfaceFlags.None);
                var iidCh = new Guid("93A0BEA3-0BD0-45DB-8E89-0B0CC1E46AC6");
                var chPtr = Vst3Com.QueryInterface(chUnk, in iidCh);
                Vst3Com.Release(chUnk);
                if (chPtr != IntPtr.Zero)
                {
                    Vst3Com.CtrlSetComponentHandler(ctrlRaw, chPtr);
                    Vst3Com.Release(chPtr);
                }

                var editorStr = Marshal.StringToHGlobalAnsi("editor");
                try
                {
                    viewRaw = Vst3Com.CtrlCreateView(ctrlRaw, editorStr);
                }
                catch { viewRaw = IntPtr.Zero; }
                finally { Marshal.FreeHGlobal(editorStr); }
            }

            var cachedInfo = new MultiOutInfo(outBuses, evInBuses, names);
            InspectCache.TryAdd($"{vst3Path}|{classId ?? string.Empty}", cachedInfo);
            var session = new MultiOutSession(mod, factoryRaw, compRaw, procRaw, ctrlRaw, viewRaw, compCpRaw, ctrlCpRaw, host, compHandler, paramChanges, cw, outBuses, inBuses, evInBuses, names, outArrs, inArrs);
            if (ctrlRaw != IntPtr.Zero && ctrlRaw != compRaw)
            {
                try { session.SyncComponentStateToController(); }
                catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Open.SyncState"); }
            }
            return session;
        }

        public float[] Render(int sampleRate, double bpm, IReadOnlyList<MidiNoteEvent> notes, float totalDurationSeconds)
        {
            var rate = sampleRate > 0 ? sampleRate : 44100;
            var tempo = Math.Clamp(bpm > 0 ? bpm : 120.0, 30.0, 300.0);
            int totalFrames = Math.Max(rate / 2, (int)(totalDurationSeconds * rate));
            var result = Render(rate, tempo, notes, totalFrames, midiChannel: 0);
            if (notes.Count > 0 && result.Max(Math.Abs) < 1e-6f)
                result = Render(rate, tempo, notes, totalFrames, midiChannel: 9); // GM Drum Channel 10 Fallback (z. B. Groove Agent)
            return result;
        }

        public float[] Render(int sampleRate, double bpm, IReadOnlyList<MidiNoteEvent> notes, int totalFrames, int midiChannel = 0)
        {
            const int BlockSize = 512;
            if (_procRaw == IntPtr.Zero) throw new InvalidOperationException("IAudioProcessor nicht verfügbar.");
            Vst3Com.CompSetActive(_compRaw, 0);
            fixed (ulong* pIn = _inArrs)
            fixed (ulong* pOut = _outArrs)
            {
                Vst3Com.ProcSetBusArrangements(_procRaw, InBusCount > 0 ? pIn : null, InBusCount, pOut, OutBusCount);
            }
            for (int b = 0; b < InBusCount; b++) Vst3Com.CompActivateBus(_compRaw, 0, 0, b, 1);
            for (int b = 0; b < OutBusCount; b++) Vst3Com.CompActivateBus(_compRaw, 0, 1, b, 1);
            for (int eb = 0; eb < EventInBusCount; eb++) Vst3Com.CompActivateBus(_compRaw, 1, 0, eb, 1);

            var setup = new ProcessSetup { processMode = 0, symbolicSampleSize = 0, maxSamplesPerBlock = BlockSize, sampleRate = sampleRate };
            Vst3Com.ProcSetupProcessing(_procRaw, ref setup);
            Vst3Com.CompSetActive(_compRaw, 1);
            Vst3Com.ProcSetProcessing(_procRaw, 1);

            var inBusStructs = new AudioBusBuffers[InBusCount];
            var inChPtrArrays = new float**[InBusCount];
            for (int b = 0; b < InBusCount; b++)
            {
                int ch = _inArrs[b] == 1 ? 1 : 2;
                inChPtrArrays[b] = (float**)NativeMemory.Alloc((nuint)ch, (nuint)sizeof(float*));
                for (int c = 0; c < ch; c++)
                    inChPtrArrays[b][c] = (float*)NativeMemory.AllocZeroed(BlockSize, sizeof(float));
                inBusStructs[b] = new AudioBusBuffers { numChannels = ch, silenceFlags = ulong.MaxValue, channelBuffers32 = inChPtrArrays[b] };
            }

            var busStructs = new AudioBusBuffers[OutBusCount];
            var chPtrArrays = new float**[OutBusCount];
            for (int b = 0; b < OutBusCount; b++)
            {
                int ch = _outArrs[b] == 1 ? 1 : 2;
                chPtrArrays[b] = (float**)NativeMemory.Alloc((nuint)ch, (nuint)sizeof(float*));
                for (int c = 0; c < ch; c++)
                    chPtrArrays[b][c] = (float*)NativeMemory.AllocZeroed(BlockSize, sizeof(float));
                busStructs[b] = new AudioBusBuffers { numChannels = ch, silenceFlags = 0, channelBuffers32 = chPtrArrays[b] };
            }

            var evList = new BlockEventList();
            var evUnk = _cw.GetOrCreateComInterfaceForObject(evList, CreateComInterfaceFlags.None);
            var iidEv = new Guid("3A2C4214-3463-49FE-B2C4-F397B9695A44");
            Marshal.QueryInterface(evUnk, in iidEv, out var evPtr);

            var pcUnk = _cw.GetOrCreateComInterfaceForObject(_paramChanges, CreateComInterfaceFlags.None);
            var iidPc = new Guid("A4779663-0BB6-4A56-B443-84A8466FEB9D");
            Marshal.QueryInterface(pcUnk, in iidPc, out var pcPtr);

            var sorted = notes.OrderBy(n => n.StartSeconds).ToList();
            int nextIdx = 0;
            var activeOffs = new List<(long Frame, int Pitch, int NoteId)>();
            var output = new float[totalFrames * 2];

            var pctx = new ProcessContext
            {
                state = 0x1 | 0x2 | 0x200 | 0x400 | 0x800,
                sampleRate = sampleRate,
                tempo = bpm,
                timeSigNumerator = 4,
                timeSigDenominator = 4
            };

            try
            {
                int currentFrame = 0;
                int noteIdSeq = 1;
                fixed (AudioBusBuffers* pInBuses = inBusStructs)
                fixed (AudioBusBuffers* pBuses = busStructs)
                {
                    // Kurze Warmup-Blöcke nach CompSetActive(1)/ProcSetProcessing(1), damit Sample-Streamer (z. B. Groove Agent) vor Note 0 bereit sind.
                    for (int w = 0; w < 4; w++)
                    {
                        evList.Events.Clear();
                        _paramChanges.PrepareBlock();
                        var wpd = new ProcessData
                        {
                            processMode = 0,
                            symbolicSampleSize = 0,
                            numSamples = BlockSize,
                            numInputs = InBusCount,
                            numOutputs = OutBusCount,
                            inputs = InBusCount > 0 ? pInBuses : null,
                            outputs = pBuses,
                            inputParameterChanges = pcPtr,
                            outputParameterChanges = IntPtr.Zero,
                            inputEvents = evPtr,
                            outputEvents = IntPtr.Zero,
                            processContext = (IntPtr)(&pctx)
                        };
                        Vst3Com.ProcProcess(_procRaw, ref wpd);
                    }

                    while (currentFrame < totalFrames)
                    {
                        int nSamples = Math.Min(BlockSize, totalFrames - currentFrame);
                        evList.Events.Clear();

                        while (nextIdx < sorted.Count)
                        {
                            long startFrame = (long)Math.Round(sorted[nextIdx].StartSeconds * sampleRate);
                            if (startFrame >= currentFrame + nSamples) break;
                            int offset = (int)Math.Clamp(startFrame - currentFrame, 0, nSamples - 1);
                            var n = sorted[nextIdx];
                            int nid = noteIdSeq++;
                            evList.Events.Add(VstMidiEvent.CreateNote(0, midiChannel, n.Pitch, n.Velocity,
                                true, nid, offset, pctx.projectTimeMusic));
                            activeOffs.Add((Math.Max(startFrame + 1,
                                (long)Math.Round((n.StartSeconds + n.DurationSeconds) * sampleRate)), n.Pitch, nid));
                            nextIdx++;
                        }

                        for (int i = activeOffs.Count - 1; i >= 0; i--)
                        {
                            if (activeOffs[i].Frame < currentFrame + nSamples)
                            {
                                int offset = (int)Math.Clamp(activeOffs[i].Frame - currentFrame, 0, nSamples - 1);
                                evList.Events.Add(VstMidiEvent.CreateNote(0, midiChannel, activeOffs[i].Pitch,
                                    0, false, activeOffs[i].NoteId, offset, pctx.projectTimeMusic));
                                activeOffs.RemoveAt(i);
                            }
                        }

                        evList.Events.Sort((a, b) => a.sampleOffset != b.sampleOffset
                            ? a.sampleOffset.CompareTo(b.sampleOffset) : b.type.CompareTo(a.type));
                        pctx.projectTimeSamples = currentFrame;
                        pctx.projectTimeMusic = (currentFrame / (double)sampleRate) * (bpm / 60.0);
                        _paramChanges.PrepareBlock();

                        var pd = new ProcessData
                        {
                            processMode = 0,
                            symbolicSampleSize = 0,
                            numSamples = nSamples,
                            numInputs = InBusCount,
                            numOutputs = OutBusCount,
                            inputs = InBusCount > 0 ? pInBuses : null,
                            outputs = pBuses,
                            inputParameterChanges = pcPtr,
                            outputParameterChanges = IntPtr.Zero,
                            inputEvents = evPtr,
                            outputEvents = IntPtr.Zero,
                            processContext = (IntPtr)(&pctx)
                        };

                        Vst3Com.ProcProcess(_procRaw, ref pd);

                        for (int b = 0; b < OutBusCount; b++)
                        {
                            int ch = busStructs[b].numChannels;
                            float* ch0 = chPtrArrays[b][0];
                            float* ch1 = ch > 1 ? chPtrArrays[b][1] : ch0;
                            for (int s = 0; s < nSamples; s++)
                            {
                                int outIdx = (currentFrame + s) * 2;
                                output[outIdx] += ch0[s];
                                output[outIdx + 1] += ch1[s];
                            }
                        }
                        currentFrame += nSamples;
                    }
                }
            }
            finally
            {
                _paramChanges.ClearBlock();
                Vst3Com.ProcSetProcessing(_procRaw, 0);
                Vst3Com.CompSetActive(_compRaw, 0);
                Vst3Com.Release(evPtr);
                Vst3Com.Release(evUnk);
                Vst3Com.Release(pcPtr);
                Vst3Com.Release(pcUnk);
                for (int b = 0; b < OutBusCount; b++)
                {
                    int ch = busStructs[b].numChannels;
                    for (int c = 0; c < ch; c++) NativeMemory.Free(chPtrArrays[b][c]);
                    NativeMemory.Free(chPtrArrays[b]);
                }
                for (int b = 0; b < InBusCount; b++)
                {
                    int ch = inBusStructs[b].numChannels;
                    for (int c = 0; c < ch; c++) NativeMemory.Free(inChPtrArrays[b][c]);
                    NativeMemory.Free(inChPtrArrays[b]);
                }
            }

            Vst3OfflineRenderer.NormalizePeak(output, 0.95f);
            return output;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            DetachView();
            if (_viewRaw != IntPtr.Zero) { try { Vst3Com.Release(_viewRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseView"); } _viewRaw = IntPtr.Zero; }
            if (_compRaw != IntPtr.Zero) { try { Vst3Com.CompSetActive(_compRaw, 0); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.CompSetActive"); } }
            if (_compCpRaw != IntPtr.Zero && _ctrlCpRaw != IntPtr.Zero)
            {
                try { Vst3Com.CpDisconnect(_compCpRaw, _ctrlCpRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.CpDisconnectComp"); }
                try { Vst3Com.CpDisconnect(_ctrlCpRaw, _compCpRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.CpDisconnectCtrl"); }
            }
            if (_compCpRaw != IntPtr.Zero) { try { Vst3Com.Release(_compCpRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseCompCp"); } _compCpRaw = IntPtr.Zero; }
            if (_ctrlCpRaw != IntPtr.Zero) { try { Vst3Com.Release(_ctrlCpRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseCtrlCp"); } _ctrlCpRaw = IntPtr.Zero; }
            if (_ctrlRaw != IntPtr.Zero && _ctrlRaw != _compRaw)
            {
                try { Vst3Com.PluginTerminate(_ctrlRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.TerminateCtrl"); }
                try { Vst3Com.Release(_ctrlRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseCtrl"); }
            }
            else if (_ctrlRaw != IntPtr.Zero)
            {
                try { Vst3Com.Release(_ctrlRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseCtrlShared"); }
            }
            _ctrlRaw = IntPtr.Zero;
            if (_procRaw != IntPtr.Zero) { try { Vst3Com.Release(_procRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseProc"); } _procRaw = IntPtr.Zero; }
            if (_compRaw != IntPtr.Zero)
            {
                try { Vst3Com.PluginTerminate(_compRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.TerminateComp"); }
                try { Vst3Com.Release(_compRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseComp"); }
                _compRaw = IntPtr.Zero;
            }
            if (_factoryRaw != IntPtr.Zero) { try { Vst3Com.Release(_factoryRaw); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3MultiOutRenderer.Dispose.ReleaseFactory"); } _factoryRaw = IntPtr.Zero; }
            _paramChanges.Dispose();
            _module = IntPtr.Zero;
        }
    }
}