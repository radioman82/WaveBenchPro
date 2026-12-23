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
        Owner = owner; Title = UiLocalization.GetResource("SampleLibrar_d84799ae"); Width = 580; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("Surface"); Foreground = (Brush)owner.FindResource("Text");
        Result = settings;
        var panel = new StackPanel { Margin = new Thickness(18) }; Content = panel;
        var enabled = new CheckBox { Content = UiLocalization.GetResource("SampleLibrar_19ed6e45"), IsChecked = settings.Enabled, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(enabled);

        TextBox Folder(Panel host, string title, string value)
        {
            host.Children.Add(new TextBlock { Text = title });
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 10) };
            var browse = new Button { Content = UiLocalization.GetResource("SampleLibrar_c03085ec"), MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) };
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

        var local = Folder(panel, UiLocalization.GetResource("SampleLibrar_67775a3e"), settings.LocalPath);

        var advancedPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var sync = Folder(advancedPanel, UiLocalization.GetResource("SampleLibrar_f94486af"), settings.SyncPath);
        var destination = new ComboBox
        {
            ItemsSource = new[] { UiLocalization.GetResource("SampleLibrar_a5e9384d"), UiLocalization.GetResource("SampleLibrar_b2f131b1"), UiLocalization.GetResource("SampleLibrar_f3cf4fdd") },
            SelectedIndex = (int)settings.Destination,
            Margin = new Thickness(0, 4, 0, 10)
        };
        advancedPanel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleLibrar_579b40d0") }); advancedPanel.Children.Add(destination);
        var cache = Folder(advancedPanel, UiLocalization.GetResource("SampleLibrar_07dda3f3"), settings.CachePath);
        var limit = new TextBox { Text = settings.CacheLimitMb.ToString(), Margin = new Thickness(0, 4, 0, 10) };
        advancedPanel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SampleLibrar_066d7712") }); advancedPanel.Children.Add(limit);

        var advancedTools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
        var check = new Button { Content = UiLocalization.GetResource("SampleLibrar_003bbdc9"), Margin = new Thickness(0, 0, 8, 0) };
        var clear = new Button { Content = UiLocalization.GetResource("SampleLibrar_26f91580") };
        advancedTools.Children.Add(check); advancedTools.Children.Add(clear);
        advancedPanel.Children.Add(advancedTools);

        var advancedExpander = new Expander
        {
            Header = UiLocalization.GetResource("SampleLibrar_a7da9163"),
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
            Text = UiLocalization.GetResource("SampleLibrar_eb8d2421")
        };
        panel.Children.Add(status);

        SampleLibrarySettings Values() => new()
        {
            Enabled = enabled.IsChecked == true,
            LocalPath = local.Text.Trim(),
            SyncPath = sync.Text.Trim(),
            CachePath = cache.Text.Trim(),
            Destination = (LibraryDestination)Math.Max(0, destination.SelectedIndex),
            CacheLimitMb = int.TryParse(limit.Text, out var mb) && mb is > 0 and <= 65536 ? mb : throw new ArgumentException(UiLocalization.GetResource("SampleLibrar_60f91662"))
        };

        check.Click += async (_, _) =>
        {
            try
            {
                var v = Values(); status.Text = await Task.Run(() =>
            UiLocalization.Format(
                "SampleLibrary_FolderStatus",
                UiLocalization.GetResource(Directory.Exists(v.LocalPath) ? "SampleLibrary_Reachable" : "SampleLibrary_Missing"),
                UiLocalization.GetResource(Directory.Exists(v.SyncPath) ? "SampleLibrary_Reachable" : "SampleLibrary_NotSetOrMissing")));
            }
            catch (Exception e) { status.Text = e.Message; }
        };
        clear.Click += async (_, _) =>
        {
            try
            {
                var library = new SampleLibrary(Values());
                var cleared = await Task.Run(library.ClearTransferCache);
                status.Text = UiLocalization.Format("SampleLibrar_13a0a9ab", cleared);
            }
            catch (Exception e) { status.Text = e.Message; }
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var openFolder = new Button { Content = UiLocalization.GetResource("SampleLibrar_94398021"), Margin = new Thickness(0, 0, 8, 0) };
        openFolder.Click += (_, _) =>
        {
            var root = local.Text.Trim();
            var imported = Path.Combine(root, "Samples", "Imported");
            var target = Directory.Exists(imported) ? imported : root;
            if (Directory.Exists(target)) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            else status.Text = UiLocalization.GetResource("SampleLibrar_3e3f4f95");
        };
        var save = new Button { Content = UiLocalization.GetResource("SampleLibrar_70b73bbc"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        save.Click += async (_, _) =>
        {
            try
            {
                var v = Values();
                if (v.Enabled)
                {
                    if (!Path.IsPathFullyQualified(v.LocalPath) || !Directory.Exists(v.LocalPath))
                        throw new ArgumentException(UiLocalization.GetResource("SampleLibrar_218a9e62"));
                    if (v.SyncPath.Length > 0 && !Path.IsPathFullyQualified(v.SyncPath)) throw new ArgumentException(UiLocalization.GetResource("SampleLibrar_bd7b4f5b"));
                    if (v.CachePath.Length > 0 && !Path.IsPathFullyQualified(v.CachePath)) throw new ArgumentException(UiLocalization.GetResource("SampleLibrar_bddfeb02"));
                    await Task.Run(() => SampleLibrary.SafePath(v.LocalPath, "Samples/Imported"));
                    if (v.Destination != LibraryDestination.Local && v.SyncPath.Length == 0)
                        throw new ArgumentException(UiLocalization.GetResource("SampleLibrar_8644611c"));
                }
                Result = v; DialogResult = true;
            }
            catch (Exception e) { status.Text = e.Message; }
        };
        buttons.Children.Add(openFolder); buttons.Children.Add(save);
        buttons.Children.Add(new Button { Content = UiLocalization.GetResource("SampleLibrar_07af7cb3"), IsCancel = true }); panel.Children.Add(buttons);
    }
}