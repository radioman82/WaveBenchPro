using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using NAudio.Vst3;
using NAudio.Midi;
using NAudio.Wave;

namespace WaveBenchPro;

internal sealed partial class VstPluginDialog
{
    private void OnThreadFilterMessage(ref MSG msg, ref bool handled)
    {
        if (handled) return;
        // WM_KEYDOWN = 0x0100, VK_TAB = 0x09
        if (msg.message == 0x0100 && (int)msg.wParam == 0x09)
        {
            if (FocusManager.GetFocusedElement(this) is not TextBox)
            {
                Dispatcher.InvokeAsync(() => toggleLivePreviewAction?.Invoke());
                handled = true;
            }
        }
    }

    private static string BuildErrorText(Exception ex, Vst3PluginDescriptorBase descriptor)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"VST3-Plugin konnte nicht geladen werden: {descriptor.Name}");
        sb.AppendLine($"Pfad:        {descriptor.Path}");
        sb.AppendLine($"ClassInfo:   {descriptor.ClassInfo}");
        sb.AppendLine();

        var current = ex;
        int depth = 0;
        while (current != null)
        {
            if (depth > 0) sb.AppendLine("--- Innere Exception ---");
            sb.AppendLine($"Typ:        {current.GetType().FullName}");
            sb.AppendLine($"Nachricht:  {current.Message}");
            sb.AppendLine($"Source:     {current.Source}");
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
                sb.AppendLine($"StackTrace:\n{current.StackTrace}");
            if (current.Data?.Count > 0)
            {
                sb.AppendLine("Data:");
                foreach (System.Collections.DictionaryEntry entry in current.Data)
                    sb.AppendLine($"  {entry.Key}: {entry.Value}");
            }
            current = current.InnerException;
            depth++;
        }

        sb.AppendLine();
        sb.AppendLine("--- Geladene VST3-relevante Module im Prozess ---");
        try
        {
            var vstDlls = System.Diagnostics.Process.GetCurrentProcess().Modules
                .OfType<System.Diagnostics.ProcessModule>()
                .Where(m => m.ModuleName?.IndexOf("vst", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            m.ModuleName?.IndexOf("naudio", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.ModuleName, StringComparer.OrdinalIgnoreCase);
            foreach (var m in vstDlls)
                sb.AppendLine($"{m.ModuleName}  @ {m.FileName}");
            if (!vstDlls.Any())
                sb.AppendLine("(keine vst/naudio-Module im Prozess geladen)");
        }
        catch (Exception loadEx)
        {
            sb.AppendLine($"Modulauflistung fehlgeschlagen: {loadEx.Message}");
        }

        sb.AppendLine();
        sb.AppendLine("Tipp: Kopieren Sie diesen Text und senden Sie ihn zur Fehleranalyse.");
        return sb.ToString();
    }


    protected override void OnClosed(EventArgs e)
    {
        closing = true;
        if (ResultState is null)
            try { ResultState = CaptureInstrumentStateAsync().GetAwaiter().GetResult(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.CaptureState"); }
        try { StopInteractive(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.StopInteractive"); }
        toggleLivePreviewAction = null;
        ComponentDispatcher.ThreadFilterMessage -= OnThreadFilterMessage;
        // Zuerst die Live-Vorschau stoppen – sie läuft evtl. auf einem WasapiOut-Thread
        // durch DIESES Plugin und darf nicht auf einem disposed Plugin weiterlaufen.
        try { LivePreviewRequested?.Invoke(null, InstrumentPattern.Bassline120Bpm, null, currentBpm); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.StopLivePreview"); }
        // Reihenfolge gegen nativen Crash bei wiederholtem Öffnen:
        // 1) HwndHost explizit aufräumen, damit Child-HWNDs noch während geladenem DLL-Code zerstört werden.
        try { editorHost?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeEditorHost"); }
        editorHost = null;
        // 2) View vom HWND lösen und COM-Interfaces freigeben.
        try { view?.Detach(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DetachView"); }
        try { view?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeView"); }
        view = null;
        // 3) Plugin disposen – über den Plugin-Thread unter dem SyncGate, damit kein
        //    Process mehr in Flight ist (NAudio synchronisiert Dispose nicht gegen
        //    ein laufendes Process, siehe docs/Vst3ThreadVerification.md T4).
        if (pluginAccess is not null && plugin is not null)
        {
            try { pluginAccess.Post(() => plugin.Dispose()).GetAwaiter().GetResult(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposePluginAsync"); }
        }
        else
        {
            try { plugin?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposePlugin"); }
        }
        plugin = null;
        try { pluginAccess?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeAccess"); }
        pluginAccess = null;
        try { multiOutSession?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstPluginDialog.OnClosed.DisposeMultiOut"); }
        // 4) Modul verbleibt sicher im Vst3ModulePool (kein FreeLibrary während Prozesslaufzeit).
        module = null;
        base.OnClosed(e);
    }
}
