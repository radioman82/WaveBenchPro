using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WellenEditor;

internal sealed class InstrumentPickerWindow : Window
{
    internal ListBox Instruments { get; }
    internal IReadOnlyList<Vst3InstrumentDescriptor> SelectedInstruments =>
        Instruments.Items.Cast<Vst3InstrumentDescriptor>().Where(item => Instruments.SelectedItems.Contains(item)).ToArray();

    internal InstrumentPickerWindow(IReadOnlyList<Vst3InstrumentDescriptor> instruments)
    {
        Title = UiLocalization.T("VST-Instrumente hinzufügen", "Add VST Instruments");
        Width = 620; Height = 440; MinWidth = 580; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(12) };
        var hint = new TextBlock
        {
            Text = UiLocalization.T("Mehrere auswählen: Strg + Klick · Bereich: Umschalt + Klick · Alle: Strg + A", "Select multiple: Ctrl + Click · Range: Shift + Click · All: Ctrl + A"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var all = new Button { Content = UiLocalization.T("Alle hinzufügen", "Add All"), IsEnabled = instruments.Count > 0 };
        var ok = new Button { Content = UiLocalization.T("Auswahl hinzufügen", "Add Selected"), IsDefault = true };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), IsCancel = true };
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