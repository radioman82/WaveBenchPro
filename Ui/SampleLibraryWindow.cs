using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace WellenEditor;

internal sealed class SampleLibraryWindow : Window
{
    public SampleLibrarySettings Result { get; private set; }
    public SampleLibraryWindow(Window owner, SampleLibrarySettings settings)
    {
        Owner = owner; Title = UiLocalization.T("Samplebibliothek", "Sample Library"); Width = 580; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("Surface"); Foreground = (Brush)owner.FindResource("Text");
        Result = settings;
        var panel = new StackPanel { Margin = new Thickness(18) }; Content = panel;
        var enabled = new CheckBox { Content = UiLocalization.T("Samplebibliothek verwenden", "Use Sample Library"), IsChecked = settings.Enabled, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(enabled);

        TextBox Folder(Panel host, string title, string value)
        {
            host.Children.Add(new TextBlock { Text = title });
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 10) };
            var browse = new Button { Content = UiLocalization.T("Ordner wählen…", "Choose Folder…"), MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse);
            var box = new TextBox { Text = value, MinWidth = 340 }; row.Children.Add(box);
            browse.Click += (_, _) =>
            {
                var current = box.Text.Trim();
                var picker = new OpenFolderDialog { Title = title };
                if (Directory.Exists(current)) picker.InitialDirectory = current;
                if (picker.ShowDialog(this) == true) box.Text = picker.FolderName;
            };
            host.Children.Add(row); return box;
        }

        var local = Folder(panel, UiLocalization.T("Sample-Ordner", "Sample Folder"), settings.LocalPath);

        var advancedPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var sync = Folder(advancedPanel, UiLocalization.T("Optionaler Cloud-/Sync-Ordner (z. B. Google Drive, OneDrive)", "Optional Cloud / Sync Folder (e.g. Google Drive, OneDrive)"), settings.SyncPath);
        var destination = new ComboBox
        {
            ItemsSource = new[] { UiLocalization.T("Nur lokal", "Local only"), UiLocalization.T("Nur Sync-Ordner", "Sync folder only"), UiLocalization.T("Lokal & Sync-Ordner", "Local & Sync folder") },
            SelectedIndex = (int)settings.Destination,
            Margin = new Thickness(0, 4, 0, 10)
        };
        advancedPanel.Children.Add(new TextBlock { Text = UiLocalization.T("Speicherziel beim Übernehmen", "Storage destination") }); advancedPanel.Children.Add(destination);
        var cache = Folder(advancedPanel, UiLocalization.T("Transfer-Cache (leer = Windows-Standard)", "Transfer cache (empty = Windows default)"), settings.CachePath);
        var limit = new TextBox { Text = settings.CacheLimitMb.ToString(), Margin = new Thickness(0, 4, 0, 10) };
        advancedPanel.Children.Add(new TextBlock { Text = UiLocalization.T("Maximale Cachegröße (MiB)", "Maximum cache size (MiB)") }); advancedPanel.Children.Add(limit);

        var advancedTools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
        var check = new Button { Content = UiLocalization.T("Pfade prüfen", "Check Paths"), Margin = new Thickness(0, 0, 8, 0) };
        var clear = new Button { Content = UiLocalization.T("Transfer-Cache leeren", "Clear Transfer Cache") };
        advancedTools.Children.Add(check); advancedTools.Children.Add(clear);
        advancedPanel.Children.Add(advancedTools);

        var advancedExpander = new Expander
        {
            Header = UiLocalization.T("Erweitert (Cloud-Sync & Cache)", "Advanced (Cloud Sync & Cache)"),
            Foreground = (Brush)owner.FindResource("Text"),
            IsExpanded = !string.IsNullOrWhiteSpace(settings.SyncPath) || !string.IsNullOrWhiteSpace(settings.CachePath),
            Margin = new Thickness(0, 2, 0, 10),
            Content = advancedPanel
        };
        panel.Children.Add(advancedExpander);

        var status = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 12),
            Foreground = (Brush)owner.FindResource("Muted"),
            Text = UiLocalization.T("Ausdrücklich übernommene WAVs (z. B. beim Export oder in Sample Factory) werden in diesem Ordner unter Samples\\Imported gespeichert.", "Explicitly added WAVs (e.g. from Export or Sample Factory) are saved in this folder under Samples\\Imported.")
        };
        panel.Children.Add(status);

        SampleLibrarySettings Values() => new()
        {
            Enabled = enabled.IsChecked == true,
            LocalPath = local.Text.Trim(),
            SyncPath = sync.Text.Trim(),
            CachePath = cache.Text.Trim(),
            Destination = (LibraryDestination)Math.Max(0, destination.SelectedIndex),
            CacheLimitMb = int.TryParse(limit.Text, out var mb) && mb is > 0 and <= 65536 ? mb : throw new ArgumentException(UiLocalization.T("Cachegrenze: 1–65536 MiB.", "Cache limit: 1–65536 MiB."))
        };

        check.Click += async (_, _) =>
        {
            try
            {
                var v = Values(); status.Text = await Task.Run(() =>
            UiLocalization.T(
                $"Lokal: {(Directory.Exists(v.LocalPath) ? "erreichbar" : "fehlt")}; Sync-Ordner: {(Directory.Exists(v.SyncPath) ? "erreichbar" : "nicht gewählt/fehlt")}.",
                $"Local: {(Directory.Exists(v.LocalPath) ? "reachable" : "missing")}; Sync folder: {(Directory.Exists(v.SyncPath) ? "reachable" : "not set/missing")}."));
            }
            catch (Exception e) { status.Text = e.Message; }
        };
        clear.Click += async (_, _) =>
        {
            try
            {
                var library = new SampleLibrary(Values());
                var cleared = await Task.Run(library.ClearTransferCache);
                status.Text = UiLocalization.T($"{cleared} Cache-Datei(en) entfernt.", $"{cleared} cache file(s) removed.");
            }
            catch (Exception e) { status.Text = e.Message; }
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var openFolder = new Button { Content = UiLocalization.T("Ordner öffnen", "Open Folder"), Margin = new Thickness(0, 0, 8, 0) };
        openFolder.Click += (_, _) =>
        {
            var root = local.Text.Trim();
            var imported = Path.Combine(root, "Samples", "Imported");
            var target = Directory.Exists(imported) ? imported : root;
            if (Directory.Exists(target)) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            else status.Text = UiLocalization.T("Bitte zuerst einen vorhandenen Sample-Ordner wählen.", "Please choose an existing sample folder first.");
        };
        var save = new Button { Content = UiLocalization.T("Speichern", "Save"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        save.Click += async (_, _) =>
        {
            try
            {
                var v = Values();
                if (v.Enabled)
                {
                    if (!Path.IsPathFullyQualified(v.LocalPath) || !Directory.Exists(v.LocalPath))
                        throw new ArgumentException(UiLocalization.T("Bitte einen vorhandenen Sample-Ordner auswählen.", "Please select an existing sample folder."));
                    if (v.SyncPath.Length > 0 && !Path.IsPathFullyQualified(v.SyncPath)) throw new ArgumentException(UiLocalization.T("Sync-Pfad muss absolut sein.", "Sync path must be absolute."));
                    if (v.CachePath.Length > 0 && !Path.IsPathFullyQualified(v.CachePath)) throw new ArgumentException(UiLocalization.T("Cachepfad muss absolut sein.", "Cache path must be absolute."));
                    await Task.Run(() => SampleLibrary.SafePath(v.LocalPath, "Samples/Imported"));
                    if (v.Destination != LibraryDestination.Local && v.SyncPath.Length == 0)
                        throw new ArgumentException(UiLocalization.T("Für dieses Speicherziel einen Sync-Ordner auswählen.", "Please select a sync folder for this storage destination."));
                }
                Result = v; DialogResult = true;
            }
            catch (Exception e) { status.Text = e.Message; }
        };
        buttons.Children.Add(openFolder); buttons.Children.Add(save);
        buttons.Children.Add(new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), IsCancel = true }); panel.Children.Add(buttons);
    }
}