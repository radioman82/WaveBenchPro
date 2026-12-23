using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WaveBenchPro;

/// <summary>Central UI localization (German / English) backed exclusively by .resx resources.</summary>
internal static class UiLocalization
{
    private static readonly ResourceManager Resources = new("WaveBenchPro.Resources.Strings", typeof(UiLocalization).Assembly);
    private sealed record MenuOriginals(string Header, string? ToolTip, string? Gesture);
    private sealed record ControlOriginals(object? Content, string? ToolTip);

    private static readonly ConditionalWeakTable<MenuItem, MenuOriginals> MenuOriginalsMap = new();
    private static readonly ConditionalWeakTable<FrameworkElement, ControlOriginals> ControlOriginalsMap = new();
    private static readonly Lazy<Dictionary<string, string>> GermanTextToKey = new(BuildGermanTextToKeyMap);

    public static string CurrentLanguage { get; set; } = "de";
    public static bool IsEnglish => string.Equals(CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static string GetResource(string key, string fallback = "") =>
        Resources.GetString(key, IsEnglish ? CultureInfo.GetCultureInfo("en") : CultureInfo.InvariantCulture) ?? fallback;

    public static string Format(string key, params object?[] args)
    {
        var template = GetResource(key, key);
        return string.Format(CultureInfo.CurrentCulture, template, args);
    }

    public static string CanonicalHeader(MenuItem item)
    {
        if (MenuOriginalsMap.TryGetValue(item, out var orig)) return orig.Header;
        return item.Header as string ?? string.Empty;
    }

    private static Dictionary<string, string> BuildGermanTextToKeyMap()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var set = Resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        if (set is null) return map;
        foreach (DictionaryEntry entry in set)
        {
            if (entry.Key is string key && entry.Value is string val && !map.ContainsKey(val))
                map[val] = key;
        }
        return map;
    }

    private static bool TryTranslateFromResx(string germanText, out string translated)
    {
        if (IsEnglish && GermanTextToKey.Value.TryGetValue(germanText, out var key))
        {
            translated = GetResource(key, germanText);
            return true;
        }
        translated = germanText;
        return false;
    }

    private static string TranslateGesture(string? gesture)
    {
        if (string.IsNullOrEmpty(gesture) || !IsEnglish) return gesture ?? string.Empty;
        return gesture
            .Replace("Strg+", "Ctrl+", StringComparison.Ordinal)
            .Replace("Umschalt+", "Shift+", StringComparison.Ordinal)
            .Replace("Entf", "Del", StringComparison.Ordinal);
    }

    public static void ApplyToMenuItems(ItemsControl root)
    {
        foreach (var entry in root.Items)
        {
            if (entry is not MenuItem item) continue;
            if (!MenuOriginalsMap.TryGetValue(item, out var orig))
            {
                orig = new MenuOriginals(item.Header as string ?? string.Empty, item.ToolTip as string, item.InputGestureText);
                MenuOriginalsMap.Add(item, orig);
            }
            item.Header = TryTranslateFromResx(orig.Header, out var enHeader) ? enHeader : orig.Header;
            if (orig.ToolTip is not null)
                item.ToolTip = TryTranslateFromResx(orig.ToolTip, out var enTip) ? enTip : orig.ToolTip;
            if (!string.IsNullOrEmpty(orig.Gesture))
                item.InputGestureText = TranslateGesture(orig.Gesture);
            ApplyToMenuItems(item);
        }
    }

    public static void ApplyControl(FrameworkElement? element, string enContent, string? enToolTip = null)
    {
        if (element is null) return;
        if (!ControlOriginalsMap.TryGetValue(element, out var orig))
        {
            var currentContent = element switch
            {
                HeaderedContentControl hcc => hcc.Header,
                ContentControl cc => cc.Content,
                TextBlock tb => tb.Text,
                _ => null
            };
            orig = new ControlOriginals(currentContent, element.ToolTip as string);
            ControlOriginalsMap.Add(element, orig);
        }

        if (element is HeaderedContentControl headered && orig.Content is not null)
            headered.Header = IsEnglish ? enContent : orig.Content;
        else if (element is ContentControl contentControl && orig.Content is not null)
            contentControl.Content = IsEnglish ? enContent : orig.Content;
        else if (element is TextBlock textBlock && orig.Content is not null)
            textBlock.Text = IsEnglish ? enContent : orig.Content.ToString()!;

        if (enToolTip is not null)
            element.ToolTip = IsEnglish ? enToolTip : orig.ToolTip;
    }

    public static void ApplyToVisualTreeTooltips(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement fe && fe.ToolTip is string tip && !ControlOriginalsMap.TryGetValue(fe, out _))
            {
                if (GermanTextToKey.Value.ContainsKey(tip))
                {
                    ControlOriginalsMap.Add(fe, new ControlOriginals(null, tip));
                    if (TryTranslateFromResx(tip, out var enTip)) fe.ToolTip = enTip;
                }
            }
            else if (child is FrameworkElement fe2 && ControlOriginalsMap.TryGetValue(fe2, out var orig) && orig.ToolTip is not null && orig.Content is null)
            {
                fe2.ToolTip = TryTranslateFromResx(orig.ToolTip, out var enTip2) ? enTip2 : orig.ToolTip;
            }
            if (child is Visual or Visual3D) ApplyToVisualTreeTooltips(child);
        }
    }

    public static void ApplyDialogEn(DependencyObject root)
    {
        if (!IsEnglish) return;
        if (root is Window w && TryTranslateFromResx(w.Title, out var titleEn))
            w.Title = titleEn;
        if (root is HeaderedContentControl hcc && hcc.Header is string hdr && TryTranslateFromResx(hdr, out var hdrEn))
            hcc.Header = hdrEn;
        if (root is ContentControl cc && cc.Content is string content && TryTranslateFromResx(content, out var contentEn))
            cc.Content = contentEn;
        if (root is TextBlock tb && TryTranslateFromResx(tb.Text, out var textEn))
            tb.Text = textEn;
        if (root is FrameworkElement fe && fe.ToolTip is string tip && TryTranslateFromResx(tip, out var tipEn))
            fe.ToolTip = tipEn;

        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject dep)
                ApplyDialogEn(dep);
        }
    }

    private static bool translatingHint;

    public static void HookStatusTranslation(StatusBarItem hint)
    {
        if (hint is null) return;
        var descriptor = DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(StatusBarItem));
        descriptor?.AddValueChanged(hint, (_, _) =>
        {
            if (translatingHint || !IsEnglish || hint.Content is not string text || string.IsNullOrWhiteSpace(text))
                return;
            var translated = TranslateStatusText(text);
            if (!string.Equals(translated, text, StringComparison.Ordinal))
            {
                translatingHint = true;
                try { hint.Content = translated; }
                finally { translatingHint = false; }
            }
        });
    }

    public static string TranslateStatusText(string text)
    {
        if (!IsEnglish || string.IsNullOrEmpty(text)) return text;
        if (TryTranslateFromResx(text, out var exact)) return exact;
        foreach (var (dePrefix, enPrefix) in StatusPrefixesEn)
        {
            if (text.StartsWith(dePrefix, StringComparison.Ordinal))
                return enPrefix + text[dePrefix.Length..];
        }
        return TranslateDynamicStatusText(text);
    }

    private static string TranslateDynamicStatusText(string text)
    {
        if (text.EndsWith(" gespeicherte VST3-Effekte geladen. Doppelklick wendet ein Plugin an.", StringComparison.Ordinal))
            return text.Replace(" gespeicherte VST3-Effekte geladen. Doppelklick wendet ein Plugin an.", " cached VST3 effects loaded. Double-click to apply a plugin.", StringComparison.Ordinal);
        if (text.EndsWith(" VST3-Effekte verfügbar. Doppelklick auf ein Plugin wendet es auf die geöffnete Audiodatei an.", StringComparison.Ordinal))
            return text.Replace(" VST3-Effekte verfügbar. Doppelklick auf ein Plugin wendet es auf die geöffnete Audiodatei an.", " VST3 effects available. Double-click a plugin to apply it to the open audio file.", StringComparison.Ordinal);
        if (text.EndsWith(" VST3-Instrumente verfügbar. Doppelklick oder 'Öffnen' startet das Plugin.", StringComparison.Ordinal))
            return text.Replace(" VST3-Instrumente verfügbar. Doppelklick oder 'Öffnen' startet das Plugin.", " VST3 instruments available. Double-click or click 'Open' to launch.", StringComparison.Ordinal);
        if (text.EndsWith(" aus der Instrumentenliste entfernt.", StringComparison.Ordinal))
            return text.Replace(" aus der Instrumentenliste entfernt.", " removed from instrument list.", StringComparison.Ordinal);
        if (text.EndsWith(" geöffnet.", StringComparison.Ordinal) && text.StartsWith("VST3-Instrument '", StringComparison.Ordinal))
            return "VST3 instrument '" + text["VST3-Instrument '".Length..^" geöffnet.".Length] + " opened.";
        if (text.EndsWith(" s Stille eingefügt.", StringComparison.Ordinal))
            return text.Replace(" s Stille eingefügt.", " s of silence inserted.", StringComparison.Ordinal);
        if (text.EndsWith(" angewendet.", StringComparison.Ordinal))
            return text[..^" angewendet.".Length] + " applied.";
        if (text.StartsWith("Marker '", StringComparison.Ordinal) && text.EndsWith(" gesetzt.", StringComparison.Ordinal))
            return text.Replace("Marker '", "Marker '", StringComparison.Ordinal).Replace("' bei ", "' set at ", StringComparison.Ordinal)[..^" gesetzt.".Length] + ".";
        if (text.StartsWith("Marker '", StringComparison.Ordinal) && text.EndsWith("' entfernt.", StringComparison.Ordinal))
            return text[..^"' entfernt.".Length] + "' removed.";
        if (text.StartsWith("Neues Dokument '", StringComparison.Ordinal) && text.EndsWith("' erstellt.", StringComparison.Ordinal))
            return "New document '" + text["Neues Dokument '".Length..^"' erstellt.".Length] + "' created.";
        if (text.StartsWith("Auf Auswahl gekürzt (", StringComparison.Ordinal))
            return text.Replace("Auf Auswahl gekürzt (", "Trimmed to selection (", StringComparison.Ordinal).Replace(" Samples).", " samples).", StringComparison.Ordinal);
        if (text.Contains(" aus Auswahl erstellt: ", StringComparison.Ordinal))
            return text.Replace(" aus Auswahl erstellt: ", " created from selection: ", StringComparison.Ordinal).Replace(" Samples.", " samples.", StringComparison.Ordinal);
        if (text.StartsWith("Dokument '", StringComparison.Ordinal) && text.EndsWith("' ist bereits geöffnet.", StringComparison.Ordinal))
            return "Document '" + text["Dokument '".Length..^"' ist bereits geöffnet.".Length] + "' is already open.";
        if (text.StartsWith("Effektkette in '", StringComparison.Ordinal) && text.EndsWith("' gerendert.", StringComparison.Ordinal))
            return "Effect chain rendered into '" + text["Effektkette in '".Length..^"' gerendert.".Length] + "'.";
        if (text.StartsWith("Spur '", StringComparison.Ordinal) && text.EndsWith("' erfolgreich aktualisiert.", StringComparison.Ordinal))
            return "Track '" + text["Spur '".Length..^"' erfolgreich aktualisiert.".Length] + "' updated successfully.";
        if (text.StartsWith("Spur '", StringComparison.Ordinal) && text.Contains("' spielbereit über MIDI-Keyboard", StringComparison.Ordinal))
            return text.Replace("Spur '", "Track '", StringComparison.Ordinal).Replace("' spielbereit über MIDI-Keyboard", "' ready to play via MIDI keyboard", StringComparison.Ordinal);
        if (text.StartsWith("Aufnahme läuft (", StringComparison.Ordinal))
            return text.Replace("Aufnahme läuft (", "Recording (", StringComparison.Ordinal).Replace("Kanäle", "ch", StringComparison.Ordinal);
        if (text.StartsWith("Aufnahme an Position ", StringComparison.Ordinal) && text.EndsWith(" eingefügt.", StringComparison.Ordinal))
            return text.Replace("Aufnahme an Position ", "Recording inserted at sample ", StringComparison.Ordinal)[..^" eingefügt.".Length] + ".";
        if (text.StartsWith("Sample Factory abgeschlossen: ", StringComparison.Ordinal))
            return text.Replace("Sample Factory abgeschlossen: ", "Sample Factory finished: ", StringComparison.Ordinal).Replace(" Datei(en) + Manifest erstellt.", " file(s) + manifest created.", StringComparison.Ordinal);
        if (text.StartsWith("Stapelkonvertierung abgeschlossen: ", StringComparison.Ordinal))
            return text.Replace("Stapelkonvertierung abgeschlossen: ", "Batch conversion finished: ", StringComparison.Ordinal).Replace(" fehlgeschlagen", " failed", StringComparison.Ordinal);
        if (text.StartsWith("MCP-Server für ", StringComparison.Ordinal) && text.Contains(" eingerichtet (", StringComparison.Ordinal))
            return text.Replace("MCP-Server für ", "MCP server configured for ", StringComparison.Ordinal).Replace(" eingerichtet (", " (", StringComparison.Ordinal);
        if (text.StartsWith("Mehrspur-Schleife läuft. Hinweis: ", StringComparison.Ordinal))
            return "Multitrack loop playing. Note: " + text["Mehrspur-Schleife läuft. Hinweis: ".Length..];
        if (text.StartsWith("Mehrspurprojekt wird gemeinsam wiedergegeben. Hinweis: ", StringComparison.Ordinal))
            return "Playing multitrack project. Note: " + text["Mehrspurprojekt wird gemeinsam wiedergegeben. Hinweis: ".Length..];
        if (text.StartsWith("Instrument-Vorschau aktiv: ", StringComparison.Ordinal))
            return "Instrument preview active: " + text["Instrument-Vorschau aktiv: ".Length..];
        if (text.StartsWith("Metronom-Klick aktiv (", StringComparison.Ordinal))
            return text.Replace("Metronom-Klick aktiv (", "Metronome click active (", StringComparison.Ordinal);
        if (text.StartsWith("Raster auf ", StringComparison.Ordinal) && text.Contains(" BPM gesetzt.", StringComparison.Ordinal))
            return text.Replace("Raster auf ", "Grid set to ", StringComparison.Ordinal).Replace(" BPM gesetzt. Clips rasten automatisch ein.", " BPM. Clips snap to grid.", StringComparison.Ordinal);
        if (text.StartsWith("Mixdown als ", StringComparison.Ordinal) && text.Contains(" erstellt: ", StringComparison.Ordinal))
            return text.Replace("Mixdown als ", "Mixdown exported as ", StringComparison.Ordinal).Replace(" erstellt: ", ": ", StringComparison.Ordinal);
        if (text.StartsWith("MIDI-Aufnahme auf '", StringComparison.Ordinal))
            return text.Replace("MIDI-Aufnahme auf '", "MIDI recording on '", StringComparison.Ordinal).Replace("' läuft – Stopp oder ● übernimmt die Aufnahme.", "' active – Stop or ● applies recording.", StringComparison.Ordinal);
        if (text.StartsWith("Liveaudio und ", StringComparison.Ordinal) && text.Contains(" MIDI-Noten auf '", StringComparison.Ordinal))
            return text.Replace("Liveaudio und ", "Live audio and ", StringComparison.Ordinal).Replace(" MIDI-Noten auf '", " MIDI note(s) recorded on '", StringComparison.Ordinal).Replace("' aufgenommen.", "'.", StringComparison.Ordinal);
        if (text.StartsWith("VST3-Instrument '", StringComparison.Ordinal))
            return text.Replace("VST3-Instrument '", "VST3 instrument '", StringComparison.Ordinal)
                .Replace("' geöffnet.", "' opened.", StringComparison.Ordinal)
                .Replace("' als neue Spur angelegt.", "' added as new track.", StringComparison.Ordinal)
                .Replace("' für Spur '", "' updated for track '", StringComparison.Ordinal);
        return text;
    }

    private static readonly (string De, string En)[] StatusPrefixesEn =
    [
        ("▶ Wiedergabe: ", "▶ Playing: "),
        ("Vorschau: ", "Preview: "),
        ("Live-Vorschau: ", "Live preview: "),
        ("Wiedergabefehler: ", "Playback error: "),
        ("Renderfehler: ", "Render error: "),
        ("Fehler bei der Audiofreigabe: ", "Audio release error: "),
        ("Wiederherstellung konnte nicht abgeschlossen werden: ", "Recovery could not be completed: "),
        ("Live-VSTi für Spur nicht bereit: ", "Live VSTi not ready for track: "),
        ("Projekt gespeichert: ", "Project saved: "),
        ("Projekt umbenannt: ", "Project renamed: "),
        ("Spur ausgewählt: ", "Track selected: "),
        ("Länge: ", "Length: "),
        ("Neues Mehrspurprojekt ", "New multitrack project "),
        ("Audio geladen: ", "Audio loaded: "),
        ("Datei geladen: ", "File loaded: "),
        ("Umbenennen nicht möglich: ", "Cannot rename: "),
        ("Recovery-Aufräumen zurückgestellt: ", "Recovery cleanup deferred: "),
        ("Datei geöffnet: ", "File opened: "),
        ("Datei gespeichert: ", "File saved: "),
        ("Gespeichert: ", "Saved: "),
        ("Exportiert: ", "Exported: "),
        ("Mixdown erstellt: ", "Mixdown created: ")
    ];
}