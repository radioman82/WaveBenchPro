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
        Owner = owner; Title = "Samplebibliothek"; Width = 660; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("Surface"); Foreground = (Brush)owner.FindResource("Text");
        Result = settings;
        var panel = new StackPanel { Margin = new Thickness(18) }; Content = panel;
        var enabled = new CheckBox { Content = "Samplebibliothek verwenden", IsChecked = settings.Enabled, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(enabled);
        TextBox Folder(string title, string value)
        {
            panel.Children.Add(new TextBlock { Text = title });
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 10) };
            var browse = new Button { Content = "Ordner wählen…", MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse);
            var box = new TextBox { Text = value, MinWidth = 370 }; row.Children.Add(box);
            browse.Click += (_, _) => { var picker = new OpenFolderDialog { Title = title };
                if (picker.ShowDialog(this) == true) box.Text = picker.FolderName; };
            panel.Children.Add(row); return box;
        }
        var local = Folder("Lokaler Bibliotheksordner (dauerhafte Medien und Fehlerkopien)", settings.LocalPath);
        var sync = Folder("Optionaler Drive-/Synchronisationsordner", settings.SyncPath);
        var cache = Folder("Lokaler Transfer-Cache (leer = Windows-Standard)", settings.CachePath);
        var destination = new ComboBox { ItemsSource = new[] { "Lokal", "Synchronisationsordner", "Beide" },
            SelectedIndex = (int)settings.Destination, Margin = new Thickness(0, 4, 0, 10) };
        panel.Children.Add(new TextBlock { Text = "Speicherziel bei ausdrücklicher Bibliotheksübernahme" }); panel.Children.Add(destination);
        var limit = new TextBox { Text = settings.CacheLimitMb.ToString(), Margin = new Thickness(0, 4, 0, 10) };
        panel.Children.Add(new TextBlock { Text = "Maximale Größe einer Cacheübertragung (MiB)" }); panel.Children.Add(limit);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12),
            Text = "Google Drive Desktop übernimmt Anmeldung und Synchronisierung. Erreichbar bedeutet nicht synchronisiert. Vorhandene Ordner werden nicht umstrukturiert. Nur ausdrücklich übernommene WAVs werden in die Speicherziele kopiert." };
        panel.Children.Add(status);
        SampleLibrarySettings Values() => new() { Enabled = enabled.IsChecked == true,
            LocalPath = local.Text.Trim(), SyncPath = sync.Text.Trim(), CachePath = cache.Text.Trim(),
            Destination = (LibraryDestination)Math.Max(0, destination.SelectedIndex),
            CacheLimitMb = int.TryParse(limit.Text, out var mb) && mb is > 0 and <= 65536 ? mb : throw new ArgumentException("Cachegrenze: 1–65536 MiB.") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var check = new Button { Content = "Pfade prüfen", Margin = new Thickness(0, 0, 8, 0) };
        check.Click += async (_, _) => { try { var v = Values(); status.Text = await Task.Run(() =>
            $"Lokal: {(Directory.Exists(v.LocalPath) ? "erreichbar" : "fehlt")}; Synchronisationsordner: {(Directory.Exists(v.SyncPath) ? "erreichbar" : "fehlt/nicht gewählt")}. Cloud-Synchronisierung: unbekannt."); }
            catch (Exception e) { status.Text = e.Message; } };
        var clear = new Button { Content = "Transfer-Cache leeren", Margin = new Thickness(0, 0, 8, 0) };
        clear.Click += async (_, _) => { try { var library = new SampleLibrary(Values());
            status.Text = $"{await Task.Run(library.ClearTransferCache)} Transferreste entfernt. Dauerhafte Medien, Aufnahmen und Bibliotheken bleiben erhalten."; }
            catch (Exception e) { status.Text = e.Message; } };
        var save = new Button { Content = "Speichern", IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        save.Click += async (_, _) =>
        {
            try
            {
                var v = Values();
                if (v.Enabled)
                {
                    if (!Path.IsPathFullyQualified(v.LocalPath) || !Directory.Exists(v.LocalPath))
                        throw new ArgumentException("Bitte einen vorhandenen lokalen Bibliotheksordner auswählen.");
                    if (v.SyncPath.Length > 0 && !Path.IsPathFullyQualified(v.SyncPath)) throw new ArgumentException("Synchronisationspfad muss absolut sein.");
                    if (v.CachePath.Length > 0 && !Path.IsPathFullyQualified(v.CachePath)) throw new ArgumentException("Cachepfad muss absolut sein.");
                    await Task.Run(() => SampleLibrary.SafePath(v.LocalPath, "Samples/Imported"));
                    if (v.Destination != LibraryDestination.Local && v.SyncPath.Length == 0)
                        throw new ArgumentException("Für dieses Speicherziel einen Synchronisationsordner auswählen.");
                }
                Result = v; DialogResult = true;
            }
            catch (Exception e) { status.Text = e.Message; }
        };
        buttons.Children.Add(check); buttons.Children.Add(clear); buttons.Children.Add(save);
        buttons.Children.Add(new Button { Content = "Abbrechen", IsCancel = true }); panel.Children.Add(buttons);
    }
}
