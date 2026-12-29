using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WaveBenchPro;

internal sealed class InstrumentPickerWindow : Window
{
    internal ListBox Instruments { get; }
    internal IReadOnlyList<Vst3InstrumentDescriptor> SelectedInstruments =>
        Instruments.Items.Cast<Vst3InstrumentDescriptor>().Where(item => Instruments.SelectedItems.Contains(item)).ToArray();

    internal InstrumentPickerWindow(IReadOnlyList<Vst3InstrumentDescriptor> instruments)
    {
        Title = UiLocalization.GetResource("InstrumentPicker_AddVSTInstruments");
        Width = 620; Height = 440; MinWidth = 580; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(12) };
        var hint = new TextBlock
        {
            Text = UiLocalization.GetResource("InstrumentPicker_SelectMultipleCtrlClick"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var all = new Button { Content = UiLocalization.GetResource("InstrumentPicker_AddAll"), IsEnabled = instruments.Count > 0 };
        var ok = new Button { Content = UiLocalization.GetResource("InstrumentPicker_AddSelected"), IsDefault = true };
        var cancel = new Button { Content = UiLocalization.GetResource("InstrumentPicker_Cancel"), IsCancel = true };
        foreach (var button in new[] { all, ok, cancel })
        {
            button.Margin = new Thickness(4); button.Padding = new Thickness(12, 4, 12, 4);
            buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        Instruments = new ListBox
        {
            ItemsSource = instruments,
            DisplayMemberPath = "DisplayName",
            SelectionMode = SelectionMode.Extended,
            SelectedIndex = instruments.Count > 0 ? 0 : -1
        };
        ok.IsEnabled = Instruments.SelectedItems.Count > 0;
        Instruments.SelectionChanged += (_, _) => ok.IsEnabled = Instruments.SelectedItems.Count > 0;
        all.Click += (_, _) => { Instruments.SelectAll(); DialogResult = true; };
        ok.Click += (_, _) => { if (Instruments.SelectedItems.Count > 0) DialogResult = true; };
        Instruments.MouseDoubleClick += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left &&
                ItemsControl.ContainerFromElement(Instruments, e.OriginalSource as DependencyObject) is ListBoxItem &&
                Instruments.SelectedItems.Count > 0) DialogResult = true;
        };
        panel.Children.Add(Instruments); Content = panel;
    }
}