using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace WellenEditor;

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

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    internal struct VstMidiEvent
    {
        [FieldOffset(0)] public int busIndex;
        [FieldOffset(4)] public int sampleOffset;
        [FieldOffset(8)] public double ppqPosition;
        [FieldOffset(16)] public ushort flags;
        [FieldOffset(18)] public ushort type; // 0 = NoteOn, 1 = NoteOff
        [FieldOffset(20)] public short channel;
        [FieldOffset(22)] public short pitch;
        [FieldOffset(24)] public float tuning;
        [FieldOffset(28)] public float velocity;
        [FieldOffset(32)] public int length;
        [FieldOffset(36)] public int noteId;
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
        public int GetName(IntPtr name)
        {
            var s = "WaveBenchPro\0".ToCharArray();
            Marshal.Copy(s, 0, name, s.Length);
            return 0;
        }
        public int CreateInstance(in Guid cid, in Guid iid, out IntPtr obj) { obj = IntPtr.Zero; return unchecked((int)0x80004002); }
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
    [Guid("6F7A21A2-8410-4E7C-828C-24E25282F632")]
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
    [Guid("93A0BEA3-0BD0-45DB-8E89-0B0CC1E46AA6")]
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
        public int BeginEdit(uint id) => 0;
        public int PerformEdit(uint id, double valueNormalized) => 0;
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

    public sealed class MultiOutSession : IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr hModule);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr GetPluginFactoryDelegate();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate byte InitDllDelegate();

        private static readonly Dictionary<string, IntPtr> LoadedModules = new(StringComparer.OrdinalIgnoreCase);
        private static readonly object ModuleLock = new();

        private IntPtr _module;
        private readonly IComponent _comp;
        private readonly IEditController? _ctrl;
        private IPlugView? _view;
        private readonly HostApp _host;
        private readonly ComponentHandler? _compHandler;
        private bool _viewAttached;
        private readonly StrategyBasedComWrappers _cw = new();
        private readonly ulong[] _outArrs;

        public int OutBusCount { get; }
        public int EventInBusCount { get; }
        public IReadOnlyList<string> BusNames { get; }
        public bool HasView => _view != null;

        private MultiOutSession(IntPtr module, IComponent comp, IEditController? ctrl, IPlugView? view, HostApp host, ComponentHandler? compHandler, int outBuses, int evInBuses, IReadOnlyList<string> busNames, ulong[] outArrs)
        {
            _module = module;
            _comp = comp;
            _ctrl = ctrl;
            _view = view;
            _host = host;
            _compHandler = compHandler;
            OutBusCount = outBuses;
            EventInBusCount = evInBuses;
            BusNames = busNames;
            _outArrs = outArrs;
        }

        public (int Width, int Height) GetViewSize()
        {
            if (_view != null && _view.GetSize(out var rect) == 0 && rect.Width > 0 && rect.Height > 0)
                return (rect.Width, rect.Height);
            return (800, 600);
        }

        private PlugFrame? _plugFrame;

        public void AttachView(IntPtr hwnd)
        {
            if (_view == null || hwnd == IntPtr.Zero) return;
            var typePtr = Marshal.StringToHGlobalAnsi("HWND");
            try
            {
                _plugFrame = new PlugFrame();
                var pfUnk = _cw.GetOrCreateComInterfaceForObject(_plugFrame, CreateComInterfaceFlags.None);
                var iidPf = new Guid("367FAF01-AFA9-4693-8D4D-A2A0ED0882A3");
                if (Marshal.QueryInterface(pfUnk, in iidPf, out var pfPtr) == 0 && pfPtr != IntPtr.Zero)
                {
                    try { _view.SetFrame(pfPtr); } catch { }
                }
                if (_view.Attached(hwnd, typePtr) == 0)
                    _viewAttached = true;
            }
            finally
            {
                Marshal.FreeHGlobal(typePtr);
            }
        }

        public void DetachView()
        {
            if (_view != null && _viewAttached)
            {
                try { _view.Removed(); } catch { }
                try { _view.SetFrame(IntPtr.Zero); } catch { }
                _viewAttached = false;
            }
            _plugFrame = null;
        }

        public static MultiOutSession Open(string vst3Path, string? classId)
        {
            IntPtr mod;
            lock (ModuleLock)
            {
                if (!LoadedModules.TryGetValue(vst3Path, out mod) || mod == IntPtr.Zero)
                {
                    mod = LoadLibrary(vst3Path);
                    if (mod == IntPtr.Zero) throw new DllNotFoundException($"VST3 konnte nicht geladen werden: {vst3Path}");
                    var initPtr = GetProcAddress(mod, "InitDll");
                    if (initPtr != IntPtr.Zero) Marshal.GetDelegateForFunctionPointer<InitDllDelegate>(initPtr)();
                    LoadedModules[vst3Path] = mod;
                }
            }

            var facPtr = GetProcAddress(mod, "GetPluginFactory");
            if (facPtr == IntPtr.Zero) throw new EntryPointNotFoundException("GetPluginFactory nicht gefunden.");

            var factoryRaw = Marshal.GetDelegateForFunctionPointer<GetPluginFactoryDelegate>(facPtr)();
            var cw = new StrategyBasedComWrappers();
            var factory = (IPluginFactory)cw.GetOrCreateObjectForComInstance(factoryRaw, CreateObjectFlags.None);

            Guid? targetCid = null;
            int count = factory.CountClasses();
            for (int i = 0; i < count; i++)
            {
                factory.GetClassInfo(i, out var info);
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
            if (!targetCid.HasValue) throw new InvalidOperationException("Keine Audio Module Class im VST3 gefunden.");

            var cid = targetCid.Value;
            var iidComp = new Guid("E831FF31-F2D5-4301-928E-BBEE25697802");
            int hr = factory.CreateInstance(in cid, in iidComp, out var compRaw);
            if (hr != 0 || compRaw == IntPtr.Zero) throw new InvalidOperationException($"CreateInstance fehlgeschlagen: 0x{hr:X8}");

            var comp = (IComponent)cw.GetOrCreateObjectForComInstance(compRaw, CreateObjectFlags.None);
            var host = new HostApp();
            var hostUnk = cw.GetOrCreateComInterfaceForObject(host, CreateComInterfaceFlags.None);
            var iidHost = new Guid("58E595CC-DB2D-4969-8B6A-AF8C36A664E5");
            Marshal.QueryInterface(hostUnk, in iidHost, out var hostPtr);
            comp.Initialize(hostPtr);

            IEditController? ctrl = null;
            IntPtr ctrlRaw = IntPtr.Zero;
            comp.GetControllerClassId(out var ctrlCid);
            if (ctrlCid != Guid.Empty && ctrlCid != cid)
            {
                var iidCtrl = new Guid("DCD7BBE3-7742-448D-A874-AACC979C759E");
                if (factory.CreateInstance(in ctrlCid, in iidCtrl, out ctrlRaw) == 0 && ctrlRaw != IntPtr.Zero)
                {
                    ctrl = (IEditController)cw.GetOrCreateObjectForComInstance(ctrlRaw, CreateObjectFlags.None);
                    ctrl.Initialize(hostPtr);
                }
            }
            else if (comp is IEditController singleCtrl)
            {
                ctrl = singleCtrl;
                ctrlRaw = compRaw;
            }

            if (ctrl != null && comp is IConnectionPoint compCp && ctrl is IConnectionPoint ctrlCp && compRaw != IntPtr.Zero && ctrlRaw != IntPtr.Zero && compRaw != ctrlRaw)
            {
                var iidCp = new Guid("70A4156F-6E6E-4026-9891-48BFAA60D8D1");
                if (Marshal.QueryInterface(compRaw, in iidCp, out var compCpPtr) == 0 &&
                    Marshal.QueryInterface(ctrlRaw, in iidCp, out var ctrlCpPtr) == 0)
                {
                    compCp.Connect(ctrlCpPtr);
                    ctrlCp.Connect(compCpPtr);
                }
            }

            int outBuses = Math.Max(1, comp.GetBusCount(0, 1));
            int evInBuses = comp.GetBusCount(1, 0);
            var outArrs = new ulong[outBuses];
            var names = new List<string>(outBuses);
            for (int b = 0; b < outBuses; b++)
            {
                comp.GetBusInfo(0, 1, b, out var bi);
                outArrs[b] = bi.channelCount == 1 ? 1UL : 3UL;
                names.Add(Marshal.PtrToStringUni((IntPtr)bi.name) ?? $"Bus {b + 1}");
            }

            if (comp is IAudioProcessor procInit)
            {
                fixed (ulong* pOutInit = outArrs)
                {
                    procInit.SetBusArrangements(null, 0, pOutInit, outBuses);
                }
                for (int b = 0; b < outBuses; b++) comp.ActivateBus(0, 1, b, 1);
                if (evInBuses > 0) comp.ActivateBus(1, 0, 0, 1);
                var setupInit = new ProcessSetup { processMode = 0, symbolicSampleSize = 0, maxSamplesPerBlock = 512, sampleRate = 44100 };
                procInit.SetupProcessing(ref setupInit);
                comp.SetActive(1);
            }

            IPlugView? plugView = null;
            ComponentHandler? compHandler = null;
            if (ctrl != null)
            {
                compHandler = new ComponentHandler();
                var chUnk = cw.GetOrCreateComInterfaceForObject(compHandler, CreateComInterfaceFlags.None);
                var iidCh = new Guid("93A0BEA3-0BD0-45DB-8E89-0B0CC1E46AA6");
                if (Marshal.QueryInterface(chUnk, in iidCh, out var chPtr) == 0 && chPtr != IntPtr.Zero)
                {
                    ctrl.SetComponentHandler(chPtr);
                }

                var editorStr = Marshal.StringToHGlobalAnsi("editor");
                try
                {
                    var viewRaw = ctrl.CreateView(editorStr);
                    if (viewRaw != IntPtr.Zero)
                        plugView = (IPlugView)cw.GetOrCreateObjectForComInstance(viewRaw, CreateObjectFlags.None);
                }
                catch { }
                finally { Marshal.FreeHGlobal(editorStr); }
            }

            var cachedInfo = new MultiOutInfo(outBuses, evInBuses, names);
            InspectCache.TryAdd($"{vst3Path}|{classId ?? string.Empty}", cachedInfo);
            return new MultiOutSession(mod, comp, ctrl, plugView, host, compHandler, outBuses, evInBuses, names, outArrs);
        }

        public float[] Render(int sampleRate, double bpm, IReadOnlyList<MidiNoteEvent> notes, float totalDurationSeconds)
        {
            var rate = sampleRate > 0 ? sampleRate : 44100;
            var tempo = Math.Clamp(bpm > 0 ? bpm : 120.0, 30.0, 300.0);
            int totalFrames = Math.Max(rate / 2, (int)(totalDurationSeconds * rate));
            return Render(rate, tempo, notes, totalFrames);
        }

        public float[] Render(int sampleRate, double bpm, IReadOnlyList<MidiNoteEvent> notes, int totalFrames)
        {
            const int BlockSize = 512;
            var proc = (IAudioProcessor)_comp;
            fixed (ulong* pOut = _outArrs)
            {
                proc.SetBusArrangements(null, 0, pOut, OutBusCount);
            }
            for (int b = 0; b < OutBusCount; b++) _comp.ActivateBus(0, 1, b, 1);
            if (EventInBusCount > 0) _comp.ActivateBus(1, 0, 0, 1);

            var setup = new ProcessSetup { processMode = 2, symbolicSampleSize = 0, maxSamplesPerBlock = BlockSize, sampleRate = sampleRate };
            proc.SetupProcessing(ref setup);
            _comp.SetActive(1);
            proc.SetProcessing(1);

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

            var pcList = new EmptyParamChanges();
            var pcUnk = _cw.GetOrCreateComInterfaceForObject(pcList, CreateComInterfaceFlags.None);
            var iidPc = new Guid("6F7A21A2-8410-4E7C-828C-24E25282F632");
            Marshal.QueryInterface(pcUnk, in iidPc, out var pcPtr);

            var sorted = notes.OrderBy(n => n.StartSeconds).ToList();
            int nextIdx = 0;
            var activeOffs = new List<(long Frame, int Pitch)>();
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
                fixed (AudioBusBuffers* pBuses = busStructs)
                {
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
                            evList.Events.Add(new VstMidiEvent
                            {
                                busIndex = 0, sampleOffset = offset, ppqPosition = pctx.projectTimeMusic,
                                type = 0, channel = 0, pitch = (short)Math.Clamp(n.Pitch, 0, 127),
                                velocity = Math.Clamp(n.Velocity, 0f, 1f), noteId = nid
                            });
                            activeOffs.Add(((long)Math.Round((n.StartSeconds + n.DurationSeconds) * sampleRate), n.Pitch));
                            nextIdx++;
                        }

                        for (int i = activeOffs.Count - 1; i >= 0; i--)
                        {
                            if (activeOffs[i].Frame < currentFrame + nSamples)
                            {
                                int offset = (int)Math.Clamp(activeOffs[i].Frame - currentFrame, 0, nSamples - 1);
                                evList.Events.Add(new VstMidiEvent
                                {
                                    busIndex = 0, sampleOffset = offset, ppqPosition = pctx.projectTimeMusic,
                                    type = 1, channel = 0, pitch = (short)Math.Clamp(activeOffs[i].Pitch, 0, 127),
                                    velocity = 0f, noteId = -1
                                });
                                activeOffs.RemoveAt(i);
                            }
                        }

                        pctx.projectTimeSamples = currentFrame;
                        pctx.projectTimeMusic = (currentFrame / (double)sampleRate) * (bpm / 60.0);

                        var pd = new ProcessData
                        {
                            processMode = 2,
                            symbolicSampleSize = 0,
                            numSamples = nSamples,
                            numInputs = 0,
                            numOutputs = OutBusCount,
                            inputs = null,
                            outputs = pBuses,
                            inputParameterChanges = pcPtr,
                            outputParameterChanges = IntPtr.Zero,
                            inputEvents = evPtr,
                            outputEvents = IntPtr.Zero,
                            processContext = (IntPtr)(&pctx)
                        };

                        proc.Process(ref pd);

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
                proc.SetProcessing(0);
                _comp.SetActive(0);
                for (int b = 0; b < OutBusCount; b++)
                {
                    int ch = busStructs[b].numChannels;
                    for (int c = 0; c < ch; c++) NativeMemory.Free(chPtrArrays[b][c]);
                    NativeMemory.Free(chPtrArrays[b]);
                }
            }

            Vst3OfflineRenderer.NormalizePeak(output, 0.95f);
            return output;
        }

        public void Dispose()
        {
            DetachView();
            _view = null;
            try { _comp.SetActive(0); } catch { }
            if (_ctrl != null && !ReferenceEquals(_ctrl, _comp))
            {
                try { _ctrl.Terminate(); } catch { }
            }
            try { _comp.Terminate(); } catch { }
            _module = IntPtr.Zero;
        }
    }
}
