using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WellenEditor;

/// <summary>Zentrale UI-Lokalisierung (Deutsch / Englisch) ohne Neustart.</summary>
internal static class UiLocalization
{
    private sealed record MenuOriginals(string Header, string? ToolTip, string? Gesture);
    private sealed record ControlOriginals(object? Content, string? ToolTip);

    private static readonly ConditionalWeakTable<MenuItem, MenuOriginals> MenuOriginalsMap = new();
    private static readonly ConditionalWeakTable<FrameworkElement, ControlOriginals> ControlOriginalsMap = new();

    public static string CurrentLanguage { get; set; } = "de";
    public static bool IsEnglish => string.Equals(CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static string T(string de, string en) => IsEnglish ? en : de;

    public static string CanonicalHeader(MenuItem item)
    {
        if (MenuOriginalsMap.TryGetValue(item, out var orig)) return orig.Header;
        return item.Header as string ?? string.Empty;
    }

    private static readonly Dictionary<string, string> MenuHeadersEn = new(StringComparer.Ordinal)
    {
        ["_Datei"] = "_File",
        ["Audiodokument"] = "Audio Document",
        ["Neue Audiodatei"] = "New Audio Document",
        ["Audiodatei öffnen…"] = "Open Audio File…",
        ["Zuletzt verwendet"] = "Recent Files",
        ["Speichern und Exportieren"] = "Save and Export",
        ["Audiodokument speichern"] = "Save Audio Document",
        ["Audiodokument speichern unter…"] = "Save Audio Document As…",
        ["Audiodokument exportieren…"] = "Export Audio Document…",
        ["Stapelkonvertierung…"] = "Batch Conversion…",
        ["Schließen"] = "Close",
        ["Beenden"] = "Exit",

        ["_Bearbeiten"] = "_Edit",
        ["Rückgängig"] = "Undo",
        ["Wiederholen"] = "Redo",
        ["Ausschneiden"] = "Cut",
        ["Kopieren"] = "Copy",
        ["Einfügen"] = "Paste",
        ["Löschen"] = "Delete",
        ["Stille einfügen…"] = "Insert Silence…",
        ["Auswahl durch Stille ersetzen"] = "Silence Selection",
        ["Neu aus Auswahl"] = "New from Selection",
        ["Am Cursor teilen"] = "Split at Cursor",
        ["Auf Auswahl kürzen"] = "Trim to Selection",
        ["Auswahl präzise setzen…"] = "Set Precise Selection…",
        ["Letzte Auswahl wiederherstellen"] = "Restore Last Selection",
        ["Alles auswählen"] = "Select All",

        ["_Projekt"] = "_Project",
        ["Projekt neu/öffnen"] = "New / Open Project",
        ["Neues Mehrspurprojekt…"] = "New Multitrack Project…",
        ["Projekt öffnen…"] = "Open Project…",
        ["Projekt wiederherstellen…"] = "Recover Project…",
        ["Projekt speichern"] = "Save Project",
        ["Projekt speichern unter…"] = "Save Project As…",
        ["Projekt portabel speichern…"] = "Save Portable Project…",
        ["Projekt-Metadaten…"] = "Project Metadata…",
        ["Mixdown anhören"] = "Audition Mixdown",
        ["Mixdown exportieren…"] = "Export Mixdown…",

        ["_Ansicht"] = "_View",
        ["Projektspalte"] = "Projects Pane",
        ["Dateispalte"] = "Files Pane",
        ["Zoom, Marker und Anzeige"] = "Zoom, Markers & Display",
        ["Horizontal vergrößern"] = "Zoom In Horizontally",
        ["Horizontal verkleinern"] = "Zoom Out Horizontally",
        ["Vertikal vergrößern"] = "Zoom In Vertically",
        ["Vertikal verkleinern"] = "Zoom Out Vertically",
        ["Auf Auswahl zoomen"] = "Zoom to Selection",
        ["Vorherigen Zoom wiederherstellen"] = "Restore Previous Zoom",
        ["Vorheriger Zoom"] = "Restore Previous Zoom",
        ["Gesamte Datei oder Timeline anzeigen"] = "Show Full File or Timeline",
        ["Marker"] = "Markers",
        ["Marker setzen…"] = "Add Marker…",
        ["Nächster Marker"] = "Next Marker",
        ["Vorheriger Marker"] = "Previous Marker",
        ["Marker am Cursor entfernen"] = "Remove Marker at Cursor",
        ["Alle Marker löschen"] = "Clear All Markers",
        ["Spektrogramm"] = "Spectrogram",
        ["Stereo-Pegelanzeige"] = "Stereo Level Meter",
        ["Helle Oberfläche"] = "Light Theme",
        ["Dunkle Oberfläche"] = "Dark Theme",
        ["Sprache / Language"] = "Language / Sprache",
        ["Deutsch"] = "Deutsch",
        ["English"] = "English",

        ["_Effekte"] = "_Effects",
        ["Effektkette (Native & VST3)…"] = "Effect Chain (Built-in & VST3)…",
        ["Amplitude"] = "Amplitude",
        ["Verstärken…"] = "Gain…",
        ["Normalisieren…"] = "Normalize…",
        ["Einblenden"] = "Fade In",
        ["Ausblenden"] = "Fade Out",
        ["Polarität umkehren"] = "Invert Polarity",
        ["Audio rückwärts"] = "Reverse Audio",
        ["DC-Offset entfernen"] = "Remove DC Offset",
        ["Filter"] = "Filters",
        ["Hochpass…"] = "High-Pass…",
        ["Tiefpass…"] = "Low-Pass…",
        ["Equalizer…"] = "Equalizer…",
        ["Dynamik"] = "Dynamics",
        ["Kompressor…"] = "Compressor…",
        ["Peak-Clipper…"] = "Peak Clipper…",
        ["Spur-Effektkette…"] = "Track Effect Chain…",
        ["Projekt-Master-Effekte…"] = "Project Master Effects…",
        ["Ausgewählten Clip in EditView bearbeiten…"] = "Edit Selected Clip in EditView…",

        ["_Werkzeuge"] = "_Tools",
        ["Audioanalyse…"] = "Audio Analysis…",
        ["Samples automatisch erkennen…"] = "Auto-Detect Samples…",
        ["Samplebibliothek…"] = "Sample Library…",
        ["Sample Factory…"] = "Sample Factory…",
        ["VST-Verwaltung"] = "VST Management",
        ["VST3-Effektbrowser anzeigen"] = "Show VST3 Effect Browser",
        ["VST3-Effekte neu scannen"] = "Rescan VST3 Effects",
        ["VST3-Instrumente neu scannen"] = "Rescan VST3 Instruments",
        ["Audio-Hardware…"] = "Audio Hardware…",
        ["MIDI-Eingänge aktualisieren"] = "Refresh MIDI Inputs",
        ["Einstellungen…"] = "Settings…",
        ["KI / MCP-Server"] = "AI / MCP Server",
        ["Für Hermes einrichten"] = "Configure for Hermes",
        ["Für Codex einrichten"] = "Configure for Codex",
        ["Für Antigravity einrichten"] = "Configure for Antigravity",
        ["Für Claude Desktop einrichten"] = "Configure for Claude Desktop",
        ["Für Claude Code einrichten"] = "Configure for Claude Code",
        ["Erweiterte Einstellungen und Befehle…"] = "Advanced Settings & Commands…",

        ["_Hilfe"] = "_Help",
        ["Bedienübersicht"] = "Quick Guide",
        ["Info zu WaveBench Pro"] = "About WaveBench Pro",
        ["Umbenennen…"] = "Rename…"
    };

    private static readonly Dictionary<string, string> MenuToolTipsEn = new(StringComparer.Ordinal)
    {
        ["Öffnet und speichert Audiodokumente; Projekte werden im Projektmenü verwaltet."] = "Open and save audio documents; multitrack projects are managed under Project.",
        ["Befehle zum Anlegen und Öffnen einzelner Audiodateien."] = "Commands to create and open individual audio files.",
        ["Erstellt ein leeres Audiodokument."] = "Create an empty audio document.",
        ["Öffnet Audiodateien in EditView oder importiert sie in MultitrackView."] = "Open audio files in EditView or import them into MultitrackView.",
        ["Öffnet eine zuletzt verwendete Audiodatei oder ein Projekt."] = "Reopen a recently used audio file or project.",
        ["Speichert oder exportiert das aktive einzelne Audiodokument."] = "Save or export the active audio document.",
        ["Speichert das aktive Audiodokument."] = "Save the active audio document.",
        ["Speichert das aktive Audiodokument unter einem anderen Namen."] = "Save the active audio document under a different name.",
        ["Exportiert das aktive Audiodokument in ein Ausgabeformat."] = "Export the active audio document to an audio format.",
        ["Konvertiert mehrere Audiodateien nacheinander."] = "Convert multiple audio files in one batch.",
        ["Schließt das aktive Audiodokument."] = "Close the active audio document.",
        ["Beendet WaveBench Pro."] = "Exit WaveBench Pro.",
        ["Bearbeitet die aktuelle Auswahl oder die markierten Clips und Tracks."] = "Edit the current selection or selected clips and tracks.",
        ["Macht den letzten Bearbeitungsschritt rückgängig."] = "Undo the last edit.",
        ["Stellt den zuletzt rückgängig gemachten Schritt wieder her."] = "Redo the last undone edit.",
        ["Entfernt die Auswahl und legt sie in die Zwischenablage."] = "Cut selection to clipboard.",
        ["Kopiert die Auswahl in die Zwischenablage."] = "Copy selection to clipboard.",
        ["Fügt den Inhalt der Zwischenablage am aktuellen Ziel ein."] = "Paste clipboard contents at the current target.",
        ["Entfernt die aktuelle Auswahl oder den ausgewählten Track."] = "Delete the current selection or selected track.",
        ["Fügt an der Cursorposition Stille ein."] = "Insert silence at the cursor position.",
        ["Ersetzt den ausgewählten Audiobereich durch Stille."] = "Replace the selected audio range with silence.",
        ["Erstellt ein neues Audiodokument aus der aktuellen Auswahl."] = "Create a new audio document from the current selection.",
        ["Teilt Audio oder Clip an der aktuellen Cursorposition."] = "Split audio or clip at the cursor position.",
        ["Behält nur die aktuelle Auswahl."] = "Keep only the current selection.",
        ["Erlaubt Start und Ende der Audioauswahl genau einzugeben."] = "Enter exact start and end positions for the selection.",
        ["Stellt die zuletzt verwendete Audioauswahl wieder her."] = "Restore the previous audio selection.",
        ["Wählt den Inhalt des fokussierten Arbeitsbereichs aus."] = "Select all content in the focused workspace.",
        ["Verwaltet das aktive Mehrspurprojekt und seinen Mix."] = "Manage the active multitrack project and its mix.",
        ["Erstellt, öffnet oder stellt ein Mehrspurprojekt wieder her."] = "Create, open, or recover a multitrack project.",
        ["Erstellt ein neues Mehrspurprojekt."] = "Create a new multitrack project.",
        ["Öffnet ein vorhandenes WaveBench-Projekt."] = "Open an existing WaveBench project.",
        ["Öffnet eine verfügbare Projektwiederherstellung."] = "Open an available project recovery snapshot.",
        ["Speichert das Projekt und seine benötigten Verweise."] = "Save the project and its file references.",
        ["Speichert das aktive Mehrspurprojekt."] = "Save the active multitrack project.",
        ["Speichert das Projekt unter einem anderen Namen."] = "Save the project under a new name.",
        ["Speichert das Projekt samt benötigten Medien für den portablen Austausch."] = "Save the project along with all required audio files for portable transfer.",
        ["Zeigt und bearbeitet die Metadaten des Projekts."] = "View and edit project metadata.",
        ["Rendert das Projekt vorübergehend und spielt den Mixdown ab."] = "Temporarily render and play the project mixdown.",
        ["Exportiert den Mehrspurmix als WAV, MP3, FLAC, OGG oder Opus."] = "Export the multitrack mix as WAV, MP3, FLAC, OGG, or Opus.",
        ["Steuert Panels, Zoom, Marker und Darstellung."] = "Control panels, zoom, markers, and display options.",
        ["Blendet die Projektliste links ein oder aus."] = "Show or hide the left Projects pane.",
        ["Blendet die Dateiliste links ein oder aus."] = "Show or hide the left Files pane.",
        ["Steuert den sichtbaren Ausschnitt und die Anzeigeoptionen."] = "Control visible range and display options.",
        ["Vergrößert den horizontal sichtbaren Ausschnitt."] = "Zoom in horizontally.",
        ["Verkleinert den horizontal sichtbaren Ausschnitt."] = "Zoom out horizontally.",
        ["Vergrößert die vertikale Darstellung."] = "Increase vertical height.",
        ["Verkleinert die vertikale Darstellung."] = "Decrease vertical height.",
        ["Passt den Ausschnitt an die aktuelle Auswahl an."] = "Zoom to fit the current selection.",
        ["Stellt den vorherigen Ausschnitt wieder her."] = "Restore the previous zoom range.",
        ["Zeigt die gesamte Audiodatei oder das Mehrspurprojekt."] = "Fit the entire audio file or timeline into view.",
        ["Setzt, navigiert oder entfernt Marker im aktiven Dokument oder Projekt."] = "Add, navigate, or remove markers.",
        ["Setzt einen Marker an der Cursorposition."] = "Add a marker at the cursor position.",
        ["Springt zum nächsten Marker."] = "Jump to the next marker.",
        ["Springt zum vorherigen Marker."] = "Jump to the previous marker.",
        ["Entfernt den Marker an der Cursorposition."] = "Remove the marker at the cursor position.",
        ["Entfernt alle Marker des aktiven Dokuments."] = "Remove all markers in the active document.",
        ["Zeigt die Frequenzverteilung über die Zeit."] = "Show frequency spectrum over time.",
        ["Blendet die Stereo-Pegelanzeige ein oder aus."] = "Show or hide the stereo level meter.",
        ["Wechselt zum hellen Farbschema."] = "Switch to the light color theme.",
        ["Wechselt zum dunklen Farbschema."] = "Switch to the dark color theme.",
        ["Wechselt die Programmsprache zwischen Deutsch und Englisch."] = "Switch application language between German and English.",
        ["Deutsche Oberfläche aktivieren."] = "Use German UI.",
        ["Switch UI to English."] = "Switch UI to English.",
        ["Wendet Audioeffekte auf das aktive Dokument oder die ausgewählte Mehrspurspur an."] = "Apply audio effects to the active document or selected track.",
        ["Öffnet die Effektkette für eingebaute und VST3-Effekte."] = "Open the effect chain for built-in and VST3 effects.",
        ["Ändert Lautstärke und Verlauf der Auswahl."] = "Adjust gain and envelope of the selection.",
        ["Ändert die Lautstärke der Auswahl."] = "Adjust gain of the selection.",
        ["Skaliert die Auswahl auf einen gewählten Spitzenpegel."] = "Normalize selection to a target peak level.",
        ["Blendet den Anfang der Auswahl ein."] = "Fade in the start of the selection.",
        ["Blendet das Ende der Auswahl aus."] = "Fade out the end of the selection.",
        ["Kehrt die Polarität der Auswahl um."] = "Invert polarity of the selection.",
        ["Spielt die Auswahl rückwärts ab."] = "Reverse the selected audio.",
        ["Entfernt den Gleichspannungsanteil der Auswahl."] = "Remove DC offset from the selection.",
        ["Dämpft oder hebt Frequenzbereiche der Auswahl an."] = "Attenuate or boost frequency ranges.",
        ["Dämpft Frequenzen unterhalb der Grenzfrequenz."] = "Attenuate frequencies below the cutoff.",
        ["Dämpft Frequenzen oberhalb der Grenzfrequenz."] = "Attenuate frequencies above the cutoff.",
        ["Passt ausgewählte Frequenzbereiche an."] = "Adjust frequency bands.",
        ["Steuert Lautstärkeunterschiede und Spitzenpegel."] = "Control dynamic range and peaks.",
        ["Verringert den Lautstärkeunterschied zwischen lauten und leisen Signalanteilen."] = "Reduce dynamic range between loud and quiet parts.",
        ["Begrenzt kurze Spitzenpegel."] = "Limit short peak transients.",
        ["Öffnet die Effektkette für die ausgewählte Spur."] = "Open the effect chain for the selected track.",
        ["Öffnet die Master-Effektkette für die gesamte Mehrspurwiedergabe."] = "Open the master effect chain for the multitrack mix.",
        ["Öffnet den ausgewählten Clip in der EditView für Wellenform-Effekte."] = "Open the selected clip in EditView for waveform editing.",
        ["Öffnet Analyse-, Sample-, Plugin- und Systemeinstellungen."] = "Open analysis, sample, plugin, and system tools.",
        ["Analysiert Pegel und Eigenschaften des aktiven Audios."] = "Analyze levels and properties of the active audio.",
        ["Erkennt Samplegrenzen anhand des gewählten Taktrasters."] = "Detect sample boundaries using the bar grid.",
        ["Verwaltet die konfigurierten Sampleordner."] = "Manage configured sample library folders.",
        ["Öffnet die Sample-Generierungswerkzeuge."] = "Open built-in sample generation tools.",
        ["Öffnet den Pluginbrowser oder sucht Plugins erneut."] = "Open the plugin browser or rescan plugins.",
        ["Blendet den Browser für VST3-Effekte und Instrumente rechts ein oder aus."] = "Show or hide the right-hand VST3 effects & instruments browser.",
        ["Sucht installierte VST3-Effekte erneut."] = "Rescan installed VST3 effect plugins.",
        ["Sucht installierte VST3-Instrumente erneut."] = "Rescan installed VST3 instrument plugins.",
        ["Wählt Audiogerät und Wiedergabe-/Aufnahmeparameter."] = "Select audio device and playback/capture settings.",
        ["Liest verfügbare MIDI-Eingänge erneut ein."] = "Refresh available MIDI input devices.",
        ["Öffnet die Anwendungseinstellungen (inkl. Ordner und experimenteller Blockwiedergabe)."] = "Open application settings (folders, plugin scan, block playback).",
        ["Verbindet WaveBench mit kompatiblen MCP-Clients."] = "Connect WaveBench with compatible MCP clients.",
        ["Richtet den MCP-Zugriff für Hermes ein."] = "Configure MCP integration for Hermes.",
        ["Richtet den MCP-Zugriff für Codex ein."] = "Configure MCP integration for Codex.",
        ["Richtet den MCP-Zugriff für Antigravity ein."] = "Configure MCP integration for Antigravity.",
        ["Richtet den MCP-Zugriff für Claude Desktop ein."] = "Configure MCP integration for Claude Desktop.",
        ["Richtet den MCP-Zugriff für Claude Code ein."] = "Configure MCP integration for Claude Code.",
        ["Öffnet die erweiterten MCP-Einstellungen."] = "Open advanced MCP settings and commands.",
        ["Zeigt Bedienhinweise und Programminformationen."] = "Show quick guide and application information.",
        ["Zeigt die wichtigsten Bedienwege und Tastenkürzel."] = "Show main workflows and keyboard shortcuts.",
        ["Zeigt Versions- und Programminformationen."] = "Show version and application information.",
        ["Erstellt ein neues Audiodokument aus dem markierten Bereich."] = "Create a new audio document from the selection.",
        ["Teilt das Dokument an der Cursorposition in zwei Teile."] = "Split document into two parts at cursor.",
        ["Behält nur den markierten Bereich."] = "Keep only the selected range.",
        ["Kopiert den ausgewählten Audiobereich."] = "Copy selected audio range.",
        ["Entfernt den ausgewählten Audiobereich und kopiert ihn."] = "Cut selected audio range.",
        ["Fügt Audio aus der Zwischenablage an der Cursorposition ein."] = "Paste audio from clipboard at cursor.",
        ["Entfernt den ausgewählten Audiobereich."] = "Delete selected audio range."
    };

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
            item.Header = IsEnglish && MenuHeadersEn.TryGetValue(orig.Header, out var enHeader) ? enHeader : orig.Header;
            if (orig.ToolTip is not null)
                item.ToolTip = IsEnglish && MenuToolTipsEn.TryGetValue(orig.ToolTip, out var enTip) ? enTip : orig.ToolTip;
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
                ContentControl cc => cc.Content,
                TextBlock tb => tb.Text,
                _ => null
            };
            orig = new ControlOriginals(currentContent, element.ToolTip as string);
            ControlOriginalsMap.Add(element, orig);
        }

        if (element is ContentControl contentControl && orig.Content is not null)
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
                if (ControlTranslationsEn.TryGetValue(tip, out var enTip))
                {
                    ControlOriginalsMap.Add(fe, new ControlOriginals(null, tip));
                    if (IsEnglish) fe.ToolTip = enTip;
                }
            }
            else if (child is FrameworkElement fe2 && ControlOriginalsMap.TryGetValue(fe2, out var orig) && orig.ToolTip is not null && orig.Content is null)
            {
                fe2.ToolTip = IsEnglish && ControlTranslationsEn.TryGetValue(orig.ToolTip, out var enTip2) ? enTip2 : orig.ToolTip;
            }
            if (child is Visual or Visual3D) ApplyToVisualTreeTooltips(child);
        }
    }

    private static readonly Dictionary<string, string> ControlTranslationsEn = new(StringComparer.Ordinal)
    {
        ["Zum Anfang"] = "Jump to Start",
        ["Zum Ende springen"] = "Jump to End",
        ["Stopp – zum Anfang"] = "Stop — Return to Start",
        ["Pause – Cursorposition behalten"] = "Pause — Keep Cursor Position",
        ["Wiedergabe"] = "Play",
        ["Aufnahme starten/stoppen (Strg+R)"] = "Start / Stop Recording (Ctrl+R)",
        ["Endlosschleife"] = "Loop Playback",
        ["Metronom-Klick in der Mehrspurwiedergabe ein-/ausschalten"] = "Toggle Metronome Click in Multitrack Playback",
        ["Rückgängig"] = "Undo",
        ["Wiederholen"] = "Redo",
        ["Keyboard für die ausgewählte Instrumentenspur"] = "MIDI keyboard for the selected instrument track",
        ["Helle Oberfläche"] = "Light Theme",
        ["Dunkle Oberfläche"] = "Dark Theme",
        ["VST-Browser ein-/ausblenden"] = "Show / Hide VST Browser",
        ["VST-Browser ausblenden"] = "Hide VST Browser",
        ["VST-Browser einblenden"] = "Show VST Browser",
        ["VST-Browser schließen"] = "Close VST Browser",
        ["Projekte zuklappen; über den seitlichen Reiter wieder öffnen"] = "Collapse Projects; reopen via side tab",
        ["Dateien zuklappen; über den seitlichen Reiter wieder öffnen"] = "Collapse Files; reopen via side tab",
        ["Projekt neu erstellen oder öffnen"] = "Create or open project",
        ["Ausgewähltes Projekt schließen / aus Liste entfernen; Original bleibt erhalten"] = "Close / remove selected project from list (original stays on disk)",
        ["Datei öffnen / im Mehrspurmodus Samples ins Projekt importieren"] = "Open file / import samples into project",
        ["Ausgewählte Datei und Projektplatzierungen entfernen; Original bleibt erhalten"] = "Remove selected file/placements (original stays on disk)",
        ["Ausgewählte Dateien aus der EditView als eigene Spuren ins Mehrspurprojekt übernehmen"] = "Send selected EditView files as separate tracks to MultitrackView",
        ["Öffnet die Effektkette mit eingebauten und VST3-Effekten"] = "Open effect chain with built-in and VST3 effects",
        ["Plugins suchen – Name oder Hersteller"] = "Search plugins by name or vendor",
        ["Spur hinzufügen"] = "Add Track",
        ["Ausgewählte Spur entfernen"] = "Remove Selected Track",
        ["F2 oder Rechtsklick zum Umbenennen"] = "F2 or right-click to rename",
        ["Doppelklick öffnet das Projekt · F2 oder Rechtsklick zum Umbenennen"] = "Double-click to open · F2 or right-click to rename"
    };
}
