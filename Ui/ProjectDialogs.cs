using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WaveBenchPro;

internal enum RecoveryChoice { Later, Restore, Discard }
internal sealed class ProjectRecoveryDialog : Window
{
    private readonly ListBox entries = new() { MinHeight = 110, MaxHeight = 300 };
    internal ProjectRecovery.Entry? Selected => (entries.SelectedItem as RecoveryRow)?.Entry;
    internal RecoveryChoice Choice { get; private set; }
    private sealed record RecoveryRow(ProjectRecovery.Entry Entry)
    { public override string ToString() => $"{Entry.Name} — {Entry.SavedUtc.ToLocalTime():g}\n{Entry.OriginalPath ?? UiLocalization.GetResource("ProjectDialo_cdafa4d0")}"; }
    internal ProjectRecoveryDialog(Window? owner, IReadOnlyList<ProjectRecovery.Entry> candidates)
    {
        if (owner is not null) Owner = owner; Title = UiLocalization.GetResource("ProjectDialo_b24bc6f3"); Width = 650; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("ProjectDialo_8df2cb56"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        foreach (var candidate in candidates) entries.Items.Add(new RecoveryRow(candidate));
        if (entries.Items.Count > 0) entries.SelectedIndex = 0; panel.Children.Add(entries);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var (label, choice) in new[] { (UiLocalization.GetResource("ProjectDialo_98f492b5"), RecoveryChoice.Restore), (UiLocalization.GetResource("ProjectDialo_24cc57bc"), RecoveryChoice.Discard), (UiLocalization.GetResource("ProjectDialo_a1ec84cf"), RecoveryChoice.Later) })
        {
            var button = new Button { Content = label, MinWidth = 120, Margin = new Thickness(4), IsCancel = choice == RecoveryChoice.Later };
            button.Click += (_, _) => { Choice = choice; DialogResult = choice != RecoveryChoice.Later; }; buttons.Children.Add(button);
        }
        panel.Children.Add(buttons); Content = panel;
    }
}
internal sealed class ProjectRelinkDialog : Window
{
    private readonly Dictionary<Guid, TextBox> paths = new();
    private readonly CancellationTokenSource cancellation = new();
    internal IReadOnlyDictionary<Guid, string>? Result { get; private set; }
    internal ProjectRelinkDialog(Window? owner, IReadOnlyList<ProjectStorage.SourceIssue> issues)
    {
        if (owner is not null) Owner = owner; Title = UiLocalization.GetResource("ProjectDialo_8087d4d1"); Width = 760; MaxHeight = 650;
        SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("ProjectDialo_56dfe3e2"), TextWrapping = TextWrapping.Wrap });
        var rows = new StackPanel();
        foreach (var issue in issues)
        {
            rows.Children.Add(new TextBlock { Text = issue.Reason + ": " + issue.Path, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 3) });
            var row = new DockPanel(); var browse = new Button { Content = UiLocalization.GetResource("ProjectDialo_aec6b2ab"), Margin = new Thickness(8, 0, 0, 0), MinWidth = 85 };
            DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse);
            var box = new TextBox { Text = issue.Path, MinWidth = 400 }; paths.Add(issue.Id, box); row.Children.Add(box);
            browse.Click += (_, _) => { var dialog = new OpenFileDialog { Title = UiLocalization.GetResource("ProjectDialo_bcfde706"), Filter = UiLocalization.GetResource("ProjectDialo_2d4d243e") }; if (dialog.ShowDialog(this) == true) box.Text = dialog.FileName; }; rows.Children.Add(row);
        }
        panel.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 400, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }; panel.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = UiLocalization.GetResource("ProjectDialo_0a5379c0"), MinWidth = 150, Margin = new Thickness(4), IsDefault = true };
        var cancel = new Button { Content = UiLocalization.GetResource("ProjectDialo_07af7cb3"), MinWidth = 100, Margin = new Thickness(4), IsCancel = true };
        ok.Click += async (_, _) =>
        {
            ok.IsEnabled = false; error.Text = UiLocalization.GetResource("ProjectDialo_4bea786e");
            try { var result = paths.ToDictionary(pair => pair.Key, pair => pair.Value.Text); await ProjectStorage.ValidateRelinksAsync(issues, result, cancellation.Token); Result = result; DialogResult = true; }
            catch (OperationCanceledException) { }
            catch (Exception e) { error.Text = e.Message; }
            finally { ok.IsEnabled = true; }
        };
        Closed += (_, _) => cancellation.Cancel(); buttons.Children.Add(ok); buttons.Children.Add(cancel); panel.Children.Add(buttons); Content = panel;
    }
}