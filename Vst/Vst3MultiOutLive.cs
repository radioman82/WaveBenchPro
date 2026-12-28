using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using NAudio.Midi;
using NAudio.Wave;

namespace WaveBenchPro;

public static unsafe partial class Vst3MultiOutRenderer
{
    public sealed partial class MultiOutSession
    {
        internal IMidiInstrument CreateLiveInstrument(int rate, double bpm) => new LiveInstrument(this, rate, bpm);

        private sealed class LiveInstrument : IMidiInstrument, IDisposable
        {
            private readonly MultiOutSession session;
            private readonly BlockEventList events = new();
            private readonly HashSet<(int Channel, int Pitch)> held = new();
            private readonly HashSet<(int Channel, int Pitch)> sustained = new();
            private readonly bool[] pedal = new bool[16];
            private AudioBusBuffers* inputs;
            private AudioBusBuffers* outputs;
            private IntPtr eventUnk, eventPtr, paramUnk, paramPtr;
            private readonly EmptyParamChanges parameters = new();
            private ProcessContext context;
            private bool disposed;
            public WaveFormat WaveFormat { get; }
            private const int Block = 128;

            internal LiveInstrument(MultiOutSession session, int rate, double bpm)
            {
                this.session = session;
                WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);
                context = new ProcessContext
                {
                    state = 0x1 | 0x2 | 0x200 | 0x400 | 0x800,
                    sampleRate = rate,
                    tempo = bpm,
                    timeSigNumerator = 4,
                    timeSigDenominator = 4
                };
                try
                {
                    Vst3Com.CompSetActive(session._compRaw, 0);
                    fixed (ulong* pi = session._inArrs)
                    fixed (ulong* po = session._outArrs)
                    {
                        // Many plugins (e.g. Korg WAVESTATION) return kNotImplemented (0x80004001) or kResultFalse (1)
                        // from setBusArrangements and keep their default stereo bus. Match offline renderer behavior.
                        CheckOptional(Vst3Com.ProcSetBusArrangements(
                            session._procRaw,
                            session.InBusCount > 0 ? pi : null,
                            session.InBusCount,
                            po,
                            session.OutBusCount), allowFalse: true);
                    }
                    inputs = session.InBusCount > 0 ? Allocate(session._inArrs) : null;
                    outputs = Allocate(session._outArrs);
                    for (int i = 0; i < session.InBusCount; i++) Vst3Com.CompActivateBus(session._compRaw, 0, 0, i, 1);
                    for (int i = 0; i < session.OutBusCount; i++) Vst3Com.CompActivateBus(session._compRaw, 0, 1, i, 1);
                    for (int i = 0; i < session.EventInBusCount; i++) Vst3Com.CompActivateBus(session._compRaw, 1, 0, i, 1);
                    var setup = new ProcessSetup { processMode = 0, symbolicSampleSize = 0, maxSamplesPerBlock = Block, sampleRate = rate };
                    Check(Vst3Com.ProcSetupProcessing(session._procRaw, ref setup));
                    eventUnk = session._cw.GetOrCreateComInterfaceForObject(events, CreateComInterfaceFlags.None);
                    var iid = new Guid("3A2C4214-3463-49FE-B2C4-F397B9695A44");
                    Marshal.QueryInterface(eventUnk, in iid, out eventPtr);
                    paramUnk = session._cw.GetOrCreateComInterfaceForObject(parameters, CreateComInterfaceFlags.None);
                    iid = new Guid("6F7A21A2-8410-4E7C-828C-24E25282F632");
                    Marshal.QueryInterface(paramUnk, in iid, out paramPtr);
                    Check(Vst3Com.CompSetActive(session._compRaw, 1));
                    CheckOptional(Vst3Com.ProcSetProcessing(session._procRaw, 1), allowFalse: true);
                }
                catch { Dispose(); throw; }
            }

            private static void Check(int result)
            {
                if (result != 0)
                    throw new InvalidOperationException(
                        UiLocalization.IsEnglish
                            ? $"VST3 live processing failed: 0x{result:X8}"
                            : $"VST3-Live-Verarbeitung fehlgeschlagen: 0x{result:X8}");
            }

            private static void CheckOptional(int result, bool allowFalse = false)
            {
                if (result == 0) return;
                if (result == unchecked((int)0x80004001)) return; // kNotImplemented (legal per VST3 SDK)
                if (allowFalse && result == 1) return; // kResultFalse
                Check(result);
            }
            private static AudioBusBuffers* Allocate(ulong[] arrangements)
            {
                var buses = (AudioBusBuffers*)NativeMemory.AllocZeroed((nuint)arrangements.Length, (nuint)sizeof(AudioBusBuffers));
                for (int b = 0; b < arrangements.Length; b++)
                {
                    int channels = arrangements[b] == 1 ? 1 : 2;
                    buses[b].numChannels = channels;
                    buses[b].channelBuffers32 = (float**)NativeMemory.AllocZeroed((nuint)channels, (nuint)sizeof(float*));
                    for (int c = 0; c < channels; c++) buses[b].channelBuffers32[c] = (float*)NativeMemory.AllocZeroed(Block, sizeof(float));
                }
                return buses;
            }
            private static void Free(AudioBusBuffers* buses, int count)
            {
                if (buses == null) return;
                for (int b = 0; b < count; b++)
                {
                    for (int c = 0; c < buses[b].numChannels; c++) NativeMemory.Free(buses[b].channelBuffers32[c]);
                    NativeMemory.Free(buses[b].channelBuffers32);
                }
                NativeMemory.Free(buses);
            }
            private void Note(int channel, int pitch, int velocity, bool on)
            {
                events.Events.Add(VstMidiEvent.CreateNote(0, channel, pitch, velocity / 127f,
                    on, on ? channel * 128 + pitch : -1, ppq: context.projectTimeMusic, live: true));
            }
            public void ProcessMidiEvent(MidiEvent message)
            {
                if (disposed) return;
                int channel = Math.Clamp(message.Channel - 1, 0, 15);
                if (message is NoteEvent note && (message.CommandCode == MidiCommandCode.NoteOn || message.CommandCode == MidiCommandCode.NoteOff))
                {
                    var key = (channel, note.NoteNumber);
                    if (message.CommandCode == MidiCommandCode.NoteOn && note.Velocity > 0)
                    {
                        if (sustained.Remove(key) || held.Contains(key)) Note(channel, note.NoteNumber, 0, false);
                        held.Add(key); Note(channel, note.NoteNumber, note.Velocity, true);
                    }
                    else
                    {
                        held.Remove(key);
                        if (pedal[channel]) sustained.Add(key);
                        else { sustained.Remove(key); Note(channel, note.NoteNumber, 0, false); }
                    }
                }
                else if (message is ControlChangeEvent cc)
                {
                    int controller = (int)cc.Controller;
                    if (controller == 120 || controller == 123) StopChannel(channel);
                    else if (controller == 64)
                    {
                        pedal[channel] = cc.ControllerValue >= 64;
                        if (!pedal[channel])
                        {
                            foreach (var key in new List<(int Channel, int Pitch)>(sustained))
                                if (key.Channel == channel) { Note(channel, key.Pitch, 0, false); sustained.Remove(key); }
                        }
                    }
                }
            }
            public void AllSoundOff()
            {
                if (disposed) return;
                for (int channel = 0; channel < 16; channel++) StopChannel(channel);
                held.Clear(); sustained.Clear(); Array.Clear(pedal);
            }
            private void StopChannel(int channel)
            {
                // Include notes started by the plugin's own onscreen keyboard.
                for (int pitch = 0; pitch < 128; pitch++) Note(channel, pitch, 0, false);
                held.RemoveWhere(k => k.Channel == channel);
                sustained.RemoveWhere(k => k.Channel == channel);
                pedal[channel] = false;
            }
            public int Read(Span<float> buffer)
            {
                if (disposed) { buffer.Clear(); return buffer.Length; }
                int frames = buffer.Length / 2;
                for (int start = 0; start < frames; start += Block)
                {
                    int n = Math.Min(Block, frames - start);
                    for (int b = 0; b < session.OutBusCount; b++)
                        for (int c = 0; c < outputs[b].numChannels; c++) new Span<float>(outputs[b].channelBuffers32[c], n).Clear();
                    fixed (ProcessContext* pc = &context)
                    {
                        var data = new ProcessData
                        {
                            processMode = 0,
                            symbolicSampleSize = 0,
                            numSamples = n,
                            numInputs = session.InBusCount,
                            numOutputs = session.OutBusCount,
                            inputs = inputs,
                            outputs = outputs,
                            inputEvents = eventPtr,
                            inputParameterChanges = paramPtr,
                            processContext = (IntPtr)pc
                        };
                        Check(Vst3Com.ProcProcess(session._procRaw, ref data));
                    }
                    events.Events.Clear();
                    buffer.Slice(start * 2, n * 2).Clear();
                    for (int b = 0; b < session.OutBusCount; b++)
                        for (int i = 0; i < n; i++)
                        {
                            buffer[(start + i) * 2] += outputs[b].channelBuffers32[0][i];
                            buffer[(start + i) * 2 + 1] += outputs[b].channelBuffers32[outputs[b].numChannels > 1 ? 1 : 0][i];
                        }
                    context.projectTimeSamples += n;
                    context.projectTimeMusic = context.projectTimeSamples / context.sampleRate * context.tempo / 60;
                }
                return frames * 2;
            }
            public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
            public void Dispose()
            {
                if (disposed) return;
                try
                {
                    AllSoundOff();
                    Span<float> tail = stackalloc float[Block * 2];
                    if (eventPtr != IntPtr.Zero) Read(tail);
                }
                finally
                {
                    disposed = true;
                    Vst3Com.ProcSetProcessing(session._procRaw, 0);
                    Vst3Com.CompSetActive(session._compRaw, 0);
                    if (eventPtr != IntPtr.Zero) Vst3Com.Release(eventPtr);
                    if (eventUnk != IntPtr.Zero) Vst3Com.Release(eventUnk);
                    if (paramPtr != IntPtr.Zero) Vst3Com.Release(paramPtr);
                    if (paramUnk != IntPtr.Zero) Vst3Com.Release(paramUnk);
                    Free(inputs, session.InBusCount); Free(outputs, session.OutBusCount);
                    inputs = outputs = null;
                }
            }
        }
    }
}