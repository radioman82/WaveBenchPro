using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using NAudio.Vst3;

namespace WaveBenchPro.Mcp;

internal static class VstKeyMapCaptureHost
{
    /// <summary>Child-process entry point for --vst-capture (opens native VST3 editor window).</summary>
    public static int ExecuteCaptureFile(string jobPath)
    {
        try
        {
            var job = JsonSerializer.Deserialize<KeyMapCaptureJob>(File.ReadAllText(jobPath), SampleFactoryWorkspace.JsonOptions)
                ?? throw new InvalidDataException("Invalid capture job file.");
            VstKeyMapRunner.EmitEvent(new { @event = "loading_plugin", instrument = job.Instrument, vst3_path = job.Vst3Path });

            var module = Vst3ModulePool.GetOrLoad(job.Vst3Path);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, job.ClassId);
            using var plugin = module.CreatePlugin(classInfo, 44100, 512);

            // Load existing state if present so user can tweak the kit.
            if (File.Exists(job.StateOutPath))
            {
                try { plugin.LoadState(File.ReadAllBytes(job.StateOutPath)); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "VstKeyMapCaptureHost.ExecuteCapture.LoadState"); }
            }

            VstKeyMapRunner.EmitEvent(new { @event = "waiting_for_editor", hint = "Choose kit in editor (optionally turn reverb/delay off), then close editor." });

            using var view = plugin.CreateView() ?? throw new InvalidOperationException("Plugin provides no native editor view.");
            var viewSize = view.GetSize();
            var hostWindow = new Window
            {
                Title = $"{job.Instrument} — Choose Kit & Close Window (Experimental)",
                Width = Math.Max(480, viewSize.Width + 24),
                Height = Math.Max(320, viewSize.Height + 48),
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            var editor = new VstEditorHost(view, 1.0);
            hostWindow.Content = editor;
            hostWindow.Closed += (_, _) => { try { editor.Dispose(); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "VstKeyMapCaptureHost.ExecuteCapture.DisposeEditor"); } };
            hostWindow.ShowDialog();

            var state = plugin.SaveState();
            if (state is null || state.Length == 0)
            {
                VstKeyMapRunner.EmitEvent(new { @event = "error", message = "Plugin returned empty state." });
                return 1;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(job.StateOutPath))!);
            File.WriteAllBytes(job.StateOutPath, state);
            VstKeyMapRunner.EmitEvent(new { @event = "state_saved", path = job.StateOutPath, bytes = state.Length });
            return 0;
        }
        catch (Exception ex)
        {
            VstKeyMapRunner.EmitEvent(new { @event = "error", message = ex.Message });
            return 1;
        }
    }
}