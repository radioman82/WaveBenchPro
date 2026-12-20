using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WellenEditor;

/// <summary>Zentrale UI-Lokalisierung (Deutsch / Englisch) mit .resx-ResourceManager ohne Neustart.</summary>
internal static class UiLocalization
{
    private static readonly ResourceManager Resources = new("WellenEditor.Resources.Strings", typeof(UiLocalization).Assembly);
    private sealed record MenuOriginals(string Header, string? ToolTip, string? Gesture);
    private sealed record ControlOriginals(object? Content, string? ToolTip);

    private static readonly ConditionalWeakTable<MenuItem, MenuOriginals> MenuOriginalsMap = new();
    private static readonly ConditionalWeakTable<FrameworkElement, ControlOriginals> ControlOriginalsMap = new();

    public static string CurrentLanguage { get; set; } = "de";
    public static bool IsEnglish => string.Equals(CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static string GetResource(string key, string fallback = "") =>
        Resources.GetString(key, IsEnglish ? CultureInfo.GetCultureInfo("en") : CultureInfo.InvariantCulture) ?? fallback;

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
        ["Preset-Inventar…"] = "Preset Inventory…",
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
        ["Einstiegsassistent…"] = "Getting Started…",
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
        ["Scannt und prüft VST3-Instrument-Presets."] = "Scan and probe VST3 instrument presets.",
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
        ["Öffnet den Einstiegsdialog für den ersten Start."] = "Open the first-start Getting Started dialog.",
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
        ["Doppelklick öffnet das Projekt · F2 oder Rechtsklick zum Umbenennen"] = "Double-click to open · F2 or right-click to rename",
        ["Zeitachse / horizontaler Zoom"] = "Timeline / horizontal zoom",
        ["Zeitachse verkleinern"] = "Zoom out horizontally",
        ["Zeitachse vergrößern"] = "Zoom in horizontally",
        ["Horizontalen Zoom zurücksetzen"] = "Reset horizontal zoom",
        ["Spurhöhe / vertikaler Zoom"] = "Track height / vertical zoom",
        ["Vertikal verkleinern"] = "Zoom out vertically",
        ["Vertikal vergrößern"] = "Zoom in vertically",
        ["Vertikalen Zoom zurücksetzen"] = "Reset vertical zoom",
        ["Audiodatei öffnen (Strg+O)"] = "Open audio file (Ctrl+O)",
        ["Nicht im Projekt · In die Spuren ziehen oder Doppelklick für EditView"] = "Not in project · Drag onto tracks or double-click for EditView",
        ["Spuren vertikal verschieben"] = "Scroll tracks vertically",
        ["Spurhöhe vergrößern"] = "Increase track height",
        ["Spurhöhe verkleinern"] = "Decrease track height",
        ["Spurhöhe zurücksetzen"] = "Reset track height",
        ["Dateispalte wieder ausklappen"] = "Reopen Files pane",
        ["Projektspalte wieder ausklappen"] = "Reopen Projects pane",
        ["Dokument aktivieren"] = "Activate document",
        ["Dokument schließen (Strg+W)"] = "Close document (Ctrl+W)",
        ["Diese Spur nicht wiedergeben"] = "Mute this track",
        ["Nur diese Spur wiedergeben"] = "Solo this track",
        ["Lautstärke"] = "Volume",
        ["Panorama"] = "Pan",
        ["Spurkopf-Breite anpassen"] = "Resize track header width",
        ["Spur stummschalten"] = "Mute track",
        ["Spur solo"] = "Solo track",
        ["Aufnahme auf dieser Spur starten/stoppen"] = "Start/stop recording on this track",
        ["Spur quantisieren (1/16 Note · Rechtsklick für Raster)"] = "Quantize track (1/16 note · right-click for grid)",
        ["Spur-Effekte bearbeiten"] = "Edit track effects",
        ["Instrument wählen / wechseln"] = "Choose / switch instrument",
        ["Audiosamples aus den eingestellten Sampleordnern wählen"] = "Choose audio samples from configured sample folders",
        ["VST-Instrument dieser Spur öffnen und anpassen (Doppelklick auf die Spur öffnet es ebenfalls)"] = "Open and edit this track's VST instrument (double-clicking the track also opens it)",
        ["Audiosamples auswählen und in diese Spur einfügen – Startordner unter Einstellungen festlegen"] = "Select and insert audio samples into this track – set default folder in Settings",
        ["dBFS: farbiger Balken = Peak, heller Streifen unten = RMS. Zahl und senkrechter Strich halten den Peak kurz fest. Rot ab −1 dBFS. CLIP = 0 dBFS erreicht; Klick löscht die CLIP-Merkung."] = "dBFS: colored bar = Peak, bright bottom strip = RMS. Number and vertical line hold recent peak. Red from −1 dBFS. CLIP = 0 dBFS reached; click clears CLIP indicator."
    };

    public static void ApplyDialogEn(DependencyObject root)
    {
        if (!IsEnglish) return;
        if (root is Window w && DialogTranslationsEn.TryGetValue(w.Title, out var titleEn))
            w.Title = titleEn;
        if (root is HeaderedContentControl hcc && hcc.Header is string hdr && DialogTranslationsEn.TryGetValue(hdr, out var hdrEn))
            hcc.Header = hdrEn;
        if (root is ContentControl cc && cc.Content is string content && DialogTranslationsEn.TryGetValue(content, out var contentEn))
            cc.Content = contentEn;
        if (root is TextBlock tb && DialogTranslationsEn.TryGetValue(tb.Text, out var textEn))
            tb.Text = textEn;
        if (root is FrameworkElement fe && fe.ToolTip is string tip && DialogTranslationsEn.TryGetValue(tip, out var tipEn))
            fe.ToolTip = tipEn;

        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject dep)
                ApplyDialogEn(dep);
        }
    }

    private static readonly Dictionary<string, string> DialogTranslationsEn = new(StringComparer.Ordinal)
    {
        // AudioHardwareWindow
        ["Audio-Hardware"] = "Audio Hardware",
        ["Shared bleibt Standard. Ein anderer Modus wird nur durch Ihre Auswahl übernommen."] = "Shared remains the default. Another mode is only applied if you select it.",
        ["Übernehmen"] = "Apply",
        ["Abbrechen"] = "Cancel",
        ["Wiedergabe"] = "Playback",
        ["Backend / Modus"] = "Backend / Mode",
        ["Gerät / Treiber"] = "Device / Driver",
        ["Rate / Ausgabeformat"] = "Rate / Output Format",
        ["WASAPI-Puffer (ms)"] = "WASAPI Buffer (ms)",
        ["ASIO: Kanäle / Frames"] = "ASIO: Channels / Frames",
        ["Kanalnummern ab 1, z.B. 1,2; leer = erste Quellkanäle"] = "1-based channel numbers, e.g. 1,2; empty = first source channels",
        ["Leer = bevorzugter Treiberpuffer; sonst exakte Framezahl"] = "Empty = preferred driver buffer; otherwise exact frame count",
        ["Formate und Puffer abfragen"] = "Query Formats & Buffer",
        ["ASIO-Control-Panel"] = "ASIO Control Panel",
        ["Aufnahme"] = "Recording",
        ["Rate / WASAPI-ms"] = "Rate / WASAPI ms",
        ["Kanalnummern ab 1, z.B. 1,2; leer = erste zwei Eingänge"] = "1-based channel numbers, e.g. 1,2; empty = first two inputs",
        ["Leer = bevorzugter Treiberpuffer"] = "Empty = preferred driver buffer",
        ["Fähigkeiten abfragen"] = "Query Capabilities",
        ["ASIO-Eingang während der Aufnahme abhören"] = "Monitor ASIO input during recording",
        ["Zum Abhören Kopfhörer verwenden. Aufnahme und Ausgabe müssen denselben ASIO-Treiber nutzen. Die Einstellung gilt bis zum Programmende."] = "Use headphones for monitoring. Input and output must use the same ASIO driver. This setting applies until the application exits.",
        ["ASIO und WASAPI Exclusive können das Gerät für andere Programme belegen. Der gewählte Backend-Modus bleibt verbindlich."] = "ASIO and WASAPI Exclusive may lock the device for other applications. The selected backend mode remains binding.",

        // McpServerWindow
        ["KI & MCP-Server Verbindung"] = "AI & MCP Server Connection",
        ["KI & MCP-Server (Model Context Protocol)"] = "AI & MCP Server (Model Context Protocol)",
        ["Verbinde einen MCP-kompatiblen KI-Client mit WaveBench Pro. Die KI und ihr Zugang werden im jeweiligen Client eingerichtet; WaveBench stellt die lokalen Audio-Werkzeuge bereit."] = "Connect an MCP-compatible AI client to WaveBench Pro. The AI and its credentials are configured in your client; WaveBench provides the local audio tools.",
        ["Schließen"] = "Close",
        ["1. Ausführbare Datei (MCP-Server)"] = "1. Executable (MCP Server)",
        ["Startbefehl für einen lokalen MCP-Client (stdio):"] = "Launch command for a local MCP client (stdio):",
        ["Befehl kopieren"] = "Copy Command",
        ["Aktuellen lokalen Pfad einsetzen (sonst Beispielpfad)"] = "Use current local path (otherwise example path)",
        ["WaveBenchPro.exe --mcp startet standardmäßig im Hintergrund (headless). Für ein sichtbares Studio-Fenster: WaveBenchPro.exe --mcp --show-ui."] = "WaveBenchPro.exe --mcp starts headless by default. For a visible studio window: WaveBenchPro.exe --mcp --show-ui.",
        ["2. Konfiguration für Hermes Agent"] = "2. Configuration for Hermes Agent",
        ["CLI-Befehl (im Terminal ausführen):"] = "CLI command (run in terminal):",
        ["CLI-Befehl kopieren"] = "Copy CLI Command",
        ["3. Beispiel für MCP-Clients mit JSON-Konfiguration"] = "3. Example for JSON-configured MCP Clients",
        ["Beispiel für einen Client mit mcpServers. Speicherort und Format hängen vom Client ab. Codex verwendet TOML; nutze dafür den Menüpunkt 'Für Codex einrichten'."] = "Example for a client using mcpServers. Location and format depend on the client. Codex uses TOML; use the 'Configure for Codex' menu item for that.",
        ["JSON-Konfiguration kopieren"] = "Copy JSON Configuration",
        ["4. Werkzeuge und Musik-Stile"] = "4. Tools and Music Styles"
    };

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
        if (StatusTranslationsEn.TryGetValue(text, out var exact)) return exact;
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

    private static readonly Dictionary<string, string> StatusTranslationsEn = new(StringComparer.Ordinal)
    {
        ["Bereit"] = "Ready",
        ["Gestoppt – Cursor am Anfang."] = "Stopped – cursor at start.",
        ["Aufnahme wird abgeschlossen."] = "Finishing recording.",
        ["Metronom-Klick ausgeschaltet."] = "Metronome click disabled.",
        ["Endlosschleife aktiviert. Taktleiste oben ziehen oder Rechtsklick für Loop-Länge."] = "Loop playback enabled. Drag the bar ruler above or right-click to set loop length.",
        ["Endlosschleife deaktiviert."] = "Loop playback disabled.",
        ["Wiedergabe gestoppt."] = "Playback stopped.",
        ["Audiogerät wird noch nicht sicher freigegeben. Neustart gesperrt."] = "Audio device is not yet safely released. Restart locked.",
        ["Mehrspur-Schleife läuft."] = "Multitrack loop playing.",
        ["Mehrspurprojekt wird gemeinsam wiedergegeben."] = "Playing multitrack project.",
        ["Schleifenwiedergabe der Auswahl."] = "Looping selection.",
        ["Endlosschleife aktiv – Stopp beendet die Wiedergabe."] = "Loop playback active – Stop ends playback.",
        ["Einmalige Wiedergabe der Auswahl."] = "Playing selection.",
        ["Wiedergabe ab Cursorposition."] = "Playing from cursor position.",
        ["Datei und ihre Clips aus dem Projekt entfernt. Die Originaldatei bleibt gespeichert."] = "File and its clips removed from project. Original file stays on disk.",
        ["Datei geschlossen. Die Originaldatei bleibt gespeichert."] = "File closed. Original file stays on disk.",
        ["Cursor am Anfang."] = "Cursor at start.",
        ["Cursor am Ende."] = "Cursor at end.",
        ["Rückgängig möglich."] = "Undo available.",
        ["Keine Rückgängig-Schritte."] = "Nothing to undo.",
        ["Kein Projektschritt zum Wiederholen."] = "No project step to redo.",
        ["Kein Projektschritt zum Rückgängigmachen."] = "No project step to undo.",
        ["Projektschritt wiederholt."] = "Project step redone.",
        ["Projektschritt rückgängig gemacht."] = "Project step undone.",
        ["Kein weiterer Marker."] = "No next marker.",
        ["Kein vorheriger Marker."] = "No previous marker.",
        ["Dateiname unverändert."] = "File name unchanged.",
        ["Normalisierung abgeschlossen."] = "Normalization complete.",
        ["Einblenden angewendet."] = "Fade in applied.",
        ["Ausblenden angewendet."] = "Fade out applied.",
        ["Bereich durch Stille ersetzt."] = "Selection replaced with silence.",
        ["Polarität umgekehrt."] = "Polarity inverted.",
        ["Audio rückwärts angeordnet."] = "Audio reversed.",
        ["DC-Offset entfernt."] = "DC offset removed.",
        ["Alle Marker gelöscht."] = "All markers deleted.",
        ["Alle Projekt-Marker gelöscht."] = "All project markers deleted.",
        ["Audio-Hardwarezuordnung gespeichert."] = "Audio hardware assignment saved.",
        ["Audiofreigabe noch nicht abgeschlossen; aktuelles Projekt bleibt erhalten."] = "Audio release not yet complete; current project kept.",
        ["Audiosamples auf eine Audiospur oder freie Fläche ziehen."] = "Drag audio samples onto an audio track or empty area.",
        ["Audiospur für Aufnahme ausgewählt. ● startet die Aufnahme an der Cursorposition."] = "Audio track selected for recording. ● starts recording at the cursor position.",
        ["Audiovorbereitung abgebrochen."] = "Audio preparation cancelled.",
        ["Auf Auswahl gezoomt."] = "Zoomed to selection.",
        ["Aufnahme benötigt einen ausgewählten Audioeingang."] = "Recording requires a selected audio input.",
        ["Aufnahme läuft – mit Stopp abschließen. Pause gilt für die Wiedergabe."] = "Recording in progress – stop to finish. Pause is for playback.",
        ["Aufnahme leer – keine Audiodaten übernommen."] = "Recording empty – no audio data captured.",
        ["Aufnahme übernommen."] = "Recording applied.",
        ["Ausgewählten Clip entfernt. Rückgängig stellt ihn wieder her; Originaldatei bleibt gespeichert."] = "Selected clip removed. Undo restores it; original file remains on disk.",
        ["Auswahl kopiert."] = "Selection copied.",
        ["Auswahl präzise gesetzt."] = "Selection set precisely.",
        ["Beim Instrumentenwechsel genau ein Instrument auswählen."] = "Select exactly one instrument when switching instruments.",
        ["Bitte BPM als Zahl eingeben, z. B. 120."] = "Please enter BPM as a number, e.g. 120.",
        ["Bitte die Clipbearbeitung vor einer Aufnahme übernehmen oder verwerfen."] = "Please apply or discard the clip edit before recording.",
        ["Bitte die Clipbearbeitung zuerst übernehmen oder verwerfen."] = "Please apply or discard the clip edit first.",
        ["Bitte die Liveaufnahme zuerst abschließen."] = "Please finish live recording first.",
        ["Bitte die Liveaufnahme zuerst mit Stopp abschließen."] = "Please stop live recording first.",
        ["Bitte die zu entfernende Datei in der linken Liste auswählen."] = "Please select the file to remove in the left list.",
        ["Bitte ein Projekt in der Liste auswählen."] = "Please select a project in the list.",
        ["Bitte laufende Aufnahme zuerst abschließen."] = "Please finish the active recording first.",
        ["Bitte laufende Projekt-I/O oder Aufnahme zuerst abschließen."] = "Please finish active project I/O or recording first.",
        ["Bitte laufenden Vorgang kurz abwarten."] = "Please wait for the current operation to finish.",
        ["Bitte zuerst Aufnahme bzw. Vorbereitung beenden."] = "Please stop recording or preparation first.",
        ["Bitte zuerst eine Spur anklicken."] = "Please click a track first.",
        ["Bitte zuerst einen Bereich markieren."] = "Please select a range first.",
        ["BPM muss zwischen 30 und 300 liegen."] = "BPM must be between 30 and 300.",
        ["Clip an der Cursorlinie getrennt. Die Teile lassen sich jetzt verschieben."] = "Clip split at cursor. Both parts can now be moved.",
        ["Clip bearbeiten. Zurück zu MultitrackView übernimmt die Änderung direkt in dieselbe Spur; Verwerfen bleibt möglich."] = "Editing clip. Back to Multitrack applies changes directly to the same track; discarding remains possible.",
        ["Clip erst übernehmen und zurückkehren; Trennen und Verschieben erfolgen in Mehrspur."] = "Apply and return from clip edit first; splitting and moving happen in Multitrack.",
        ["Clip im Beat-Raster platziert. Projekt abspielen startet alle Spuren."] = "Clip placed on beat grid. Play starts all tracks.",
        ["Clipbearbeitung öffnen abgebrochen."] = "Opening clip edit cancelled.",
        ["Das Aufnahme-Zieldokument kann erst nach dem Stoppen der Aufnahme geschlossen werden."] = "The recording target document can only be closed after stopping recording.",
        ["Die Effektkette ist umgangen oder enthält keine aktiven Effekte; die WAV blieb unverändert."] = "Effect chain is bypassed or has no active effects; WAV remained unchanged.",
        ["Diese Effektkette ist bereits gerendert. Für einen neuen Undo-Schritt zuerst einen weiteren Effekt hinzufügen."] = "This effect chain is already rendered. Add another effect for a new undo step.",
        ["Effekt bitte auf eine Spur oder auf Master FX ziehen."] = "Drag effect onto a track or Master FX.",
        ["Effekt zur Kette hinzugefügt; Rückgängig ist verfügbar."] = "Effect added to chain; Undo is available.",
        ["Einen Clip anklicken oder mit Umschalt+Ziehen einen Zeitbereich auf der Spur markieren."] = "Click a clip or Shift+drag to select a time range on the track.",
        ["Einmal innerhalb des gewünschten Clips klicken, dann Trennen am Cursor wählen."] = "Click inside the desired clip, then choose Split at Cursor.",
        ["Einzeldatei wiederhergestellt. Bitte unter neuem Namen speichern; das geöffnete Projekt blieb erhalten."] = "Single file recovered. Please save under a new name; open project remained untouched.",
        ["Export fehlgeschlagen."] = "Export failed.",
        ["Export wegen fehlender/ungültiger Projektmedien gestoppt."] = "Export stopped due to missing/invalid project media.",
        ["Export wird gerendert…"] = "Rendering export…",
        ["Für diesen Clip Übernehmen und zurück oder Verwerfen und zurück wählen."] = "Choose Back to Multitrack or Discard Changes for this clip.",
        ["Im markierten Bereich liegt auf dieser Spur kein Audio."] = "No audio on this track in the selected range.",
        ["Instrument gewechselt; MIDI/Audioclips erhalten. Live-Spiel bzw. Rendern bewusst starten."] = "Instrument switched; MIDI/audio clips kept. Start live play or render when ready.",
        ["Instrument nicht spielbereit. Bitte den MIDI-Eingang oben und die Audioausgabe prüfen."] = "Instrument not ready. Please check MIDI input above and audio output.",
        ["Instrument-Vorschau aktiv: Notenmuster läuft in Schleife – Klänge und Regler im Plugin wirken sofort hörbar."] = "Instrument preview active: pattern looping – sound and parameter changes are audible immediately.",
        ["Instrumente bitte auf eine Instrumentenspur oder freie Fläche ziehen."] = "Drag instruments onto an instrument track or empty area.",
        ["Instrumente bitte auf eine Instrumentenspur oder freie Mehrspurfläche ziehen."] = "Drag instruments onto an instrument track or empty multitrack area.",
        ["Instrumente im Mehrspurmodus hinzufügen; Doppelklick öffnet die vorhandene Instrumentenvorschau."] = "Add instruments in MultitrackView; double-click opens the existing instrument preview.",
        ["Kein gültiges Pluginziel. Instrumente gehören auf Instrumentenspuren."] = "Invalid plugin target. Instruments belong on instrument tracks.",
        ["Kein Marker am Cursor gefunden."] = "No marker found at cursor.",
        ["Kein vorheriger Zoom im Verlauf."] = "No previous zoom in history.",
        ["Keine Audioclips zum Abspielen vorhanden."] = "No audio clips to play.",
        ["Keine Datei geladen."] = "No file loaded.",
        ["Keine frühere Auswahl zum Wiederherstellen vorhanden."] = "No previous selection to restore.",
        ["Keine VST3-Effekte gefunden."] = "No VST3 effects found.",
        ["Keine VST3-Instrumente ausgewählt."] = "No VST3 instruments selected.",
        ["Letzte Auswahl wiederhergestellt."] = "Last selection restored.",
        ["Liste der in dieser Sitzung geöffneten Projekte aktualisiert."] = "Session project list updated.",
        ["Liveaufnahme gestoppt; Teilaufnahme wird gesichert."] = "Live recording stopped; partial take is being saved.",
        ["Liveaufnahme leer – keine Audiodaten übernommen."] = "Live recording empty – no audio data captured.",
        ["Liveaufnahme wird abgeschlossen. Danach kann das Fenster geschlossen werden."] = "Finishing live recording. The window can be closed afterwards.",
        ["Loop-Bereich aufgehoben."] = "Loop range cleared.",
        ["Loop-Bereich gesetzt – Endlosschleife aktiv."] = "Loop range set – loop playback active.",
        ["Markierter Bereich entfernt. Andere Clips bleiben an ihrer Position; die Lücke bleibt erhalten."] = "Selected range removed. Other clips stay in place; gap is preserved.",
        ["Medium aus dem Projekt entfernt. Datei bleibt geöffnet und gespeichert; Rückgängig stellt die Platzierungen wieder her."] = "Media removed from project. File stays open and saved; Undo restores placements.",
        ["Mehrspur-Mixdown wird gerendert…"] = "Rendering multitrack mixdown…",
        ["Mehrspur-Wiedergabe wird vorbereitet…"] = "Preparing multitrack playback…",
        ["Mixdown abgebrochen."] = "Mixdown cancelled.",
        ["Mixdown erstellt – die Originalspuren bleiben unverändert."] = "Mixdown created – original tracks remain unchanged.",
        ["Multi-Out-Instrument-Vorschau aktiv (Schleife)."] = "Multi-out instrument preview active (looping).",
        ["Neue leere Spur angelegt. Benennen und dann eine Datei links auf die Spur ziehen."] = "New empty track created. Rename it and drag a file from the left onto the track.",
        ["Öffnen abgebrochen; Projekt unverändert."] = "Open cancelled; project unchanged.",
        ["Pausiert – Play setzt an dieser Cursorposition fort."] = "Paused – Play resumes from this cursor position.",
        ["Projekt entfernt. Die Projektdatei bleibt gespeichert und kann erneut geöffnet werden."] = "Project removed. The project file stays on disk and can be reopened.",
        ["Projekt geschlossen."] = "Project closed.",
        ["Projekt geschlossen. Eigenständige geöffnete Dateien bleiben erhalten."] = "Project closed. Standalone open files remain open.",
        ["Projekt wiederhergestellt; Änderungen sind noch nicht manuell gespeichert."] = "Project recovered; changes are not yet manually saved.",
        ["Projekt wird gespeichert …"] = "Saving project…",
        ["Projekt wird noch gespeichert — bitte einen Moment warten."] = "Project is still saving — please wait a moment.",
        ["Projekt-Autosave fehlgeschlagen; bitte manuell speichern."] = "Project autosave failed; please save manually.",
        ["Projekt-Metadaten aktualisiert."] = "Project metadata updated.",
        ["Projekterstellung abgebrochen; bisheriges Projekt bleibt erhalten."] = "Project creation cancelled; current project kept.",
        ["Projektöffnen abgebrochen; aktuelles Projekt bleibt erhalten."] = "Project open cancelled; current project kept.",
        ["Projektspeichern abgebrochen; bisherige Datei bleibt erhalten."] = "Project save cancelled; previous file kept.",
        ["Sample Factory / Bibliotheksübernahme fehlgeschlagen."] = "Sample Factory / library import failed.",
        ["Sample Factory rendert..."] = "Sample Factory rendering...",
        ["Spektrogramm wird berechnet…"] = "Computing spectrogram…",
        ["Stapelkonvertierung läuft..."] = "Batch conversion running...",
        ["Ungültiger Dateiname."] = "Invalid file name.",
        ["Vorheriger Zoom wiederhergestellt."] = "Previous zoom restored.",
        ["VST3-Effektbrowser ausgeblendet."] = "VST3 effect browser hidden.",
        ["VST3-Effektbrowser rechts eingeblendet."] = "VST3 effect browser shown on the right.",
        ["VST3-Instrument konnte nicht geladen werden (Details siehe Dialog)."] = "VST3 instrument could not be loaded (see dialog for details).",
        ["VST3-Instrument konnte nicht geladen werden."] = "VST3 instrument could not be loaded.",
        ["VST3-Instrumente Scan-Dialog wird geöffnet …"] = "Opening VST3 instruments scan dialog…",
        ["VST3-Instrumenten-Scan fehlgeschlagen."] = "VST3 instruments scan failed.",
        ["VST3-Scan fehlgeschlagen."] = "VST3 scan failed.",
        ["VST3-Scan-Dialog wird geöffnet …"] = "Opening VST3 scan dialog…",
        ["VSTi-Vorhören aktiv – Sound wählen und danach übernehmen."] = "VSTi preview active – choose a sound and apply.",
        ["Weiterbearbeiten: Änderungen sind noch nicht in Mehrspur übernommen."] = "Continue editing: changes are not yet applied to Multitrack.",
        ["Wiedergabe beendet."] = "Playback finished.",
        ["Wiederherstellen abgebrochen."] = "Recovery cancelled.",
        ["Zuerst die aktuelle Clipbearbeitung übernehmen oder verwerfen."] = "Please apply or discard the current clip edit first.",
        ["Zwei getrennte Dokumente erstellt. EditView bleibt geöffnet; das Mehrspurprojekt ist unverändert. Teile bei Bedarf bewusst nach Mehrspur ziehen."] = "Created two separate documents. EditView stays open; the multitrack project is unchanged. Drag parts to Multitrack if needed."
    };
}
