using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using NAudio.Vst3;

namespace WellenEditor;

internal sealed class TrackEffectsWindow : Window
{
    private readonly Action<IEnumerable<TrackEffectSlot>> setEffects;
    private readonly Action<bool> setBypass;
    private readonly Action publish, previewPublish, play, stop;
    private readonly Action<Vst3Plugin?>? livePreview;
    private readonly int rate;
    private readonly EffectChainDraft draft;
    private TrackEffectSlot[] committed;
    private bool committedBypass, draftBypass, previewing;
    private readonly bool closeAfterApply;
    private readonly ListBox catalog = new() { SelectionMode = SelectionMode.Extended };
    private readonly ListBox chain = new() { AllowDrop = true };
    private readonly TextBox search = new();
    private readonly TextBlock hint = new();
    private readonly object[] choices;
    private Point dragStart;
    private object? draggedChoice;
    private Guid? draggedSlot;

    public TrackEffectsWindow(Window owner, MultitrackTrack track, Action publish, Action play, Action stop,
        IReadOnlyList<Vst3EffectDescriptor>? vstEffects = null, Action<Vst3Plugin?>? livePreview = null, Action? previewPublish = null)
        : this(owner, UiLocalization.T($"Spur-Effekte – {track.Name}", $"Track Effects – {track.Name}"), track.Effects, track.SetEffects, track.EffectsBypassed,
            value => track.EffectsBypassed = value, track.ProjectSampleRate, publish, play, stop, vstEffects, livePreview, previewPublish)
    { }

    public TrackEffectsWindow(Window owner, MultitrackProject project, Action publish, Action play, Action stop,
        IReadOnlyList<Vst3EffectDescriptor>? vstEffects = null, Action<Vst3Plugin?>? livePreview = null, Action? previewPublish = null)
        : this(owner, UiLocalization.T($"Master-Effekte – {project.Name}", $"Master Effects – {project.Name}"), project.MasterEffects, project.SetMasterEffects, project.MasterEffectsBypassed,
            value => project.MasterEffectsBypassed = value, project.SampleRate, publish, play, stop, vstEffects, livePreview, previewPublish)
    { }

    internal TrackEffectsWindow(Window owner, string title, IEnumerable<TrackEffectSlot> effects,
        Action<IEnumerable<TrackEffectSlot>> setEffects, bool bypass, Action<bool> setBypass, int rate,
        Action publish, Action play, Action stop, IReadOnlyList<Vst3EffectDescriptor>? vstEffects,
        Action<Vst3Plugin?>? livePreview = null, Action? previewPublish = null, bool closeAfterApply = true)
        : this(owner, title, effects.ToArray(), setEffects, bypass, setBypass, rate, publish, play, stop,
            vstEffects, livePreview, previewPublish, closeAfterApply)
    { }

    private TrackEffectsWindow(Window owner, string title, TrackEffectSlot[] effects, Action<IEnumerable<TrackEffectSlot>> setEffects,
        bool bypass, Action<bool> setBypass, int rate, Action publish, Action play, Action stop,
        IReadOnlyList<Vst3EffectDescriptor>? vstEffects, Action<Vst3Plugin?>? livePreview, Action? previewPublish, bool closeAfterApply = true)
    {
        Owner = owner; Title = title; Width = 900; Height = 580; MinWidth = 720; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = UiTheme.Brush("Surface"); Foreground = UiTheme.Brush("Text");
        catalog.Foreground = chain.Foreground = Foreground;
        catalog.Background = chain.Background = UiTheme.Brush("WaveSurface");
        catalog.BorderBrush = chain.BorderBrush = UiTheme.Brush("Line");
        if (owner?.TryFindResource(typeof(ListBoxItem)) is Style itemStyle)
            catalog.ItemContainerStyle = chain.ItemContainerStyle = itemStyle;
        this.setEffects = setEffects; this.setBypass = setBypass; this.rate = rate;
        this.closeAfterApply = closeAfterApply;
        this.publish = publish; this.previewPublish = previewPublish ?? (() => { }); this.play = play; this.stop = stop; this.livePreview = livePreview;
        committed = effects.ToArray(); committedBypass = draftBypass = bypass; draft = new(effects);
        choices = Enum.GetValues<NativeEffectKind>().Cast<object>().Concat((vstEffects ?? []).Cast<object>()).ToArray();
        var root = new DockPanel { Margin = new Thickness(14), Background = Background };
        TextElement.SetForeground(root, Foreground); TextElement.SetFontSize(root, 13);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        AddButton(footer, UiLocalization.T("▶ Anhören", "▶ Preview"), Listen);
        AddButton(footer, UiLocalization.T("Übernehmen", "Apply"), ApplyDraft);
        AddButton(footer, UiLocalization.T("■ Stopp", "■ Stop"), StopListening);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        hint.Text = UiLocalization.T("Effekte links auswählen und nach rechts ziehen. Übernehmen speichert die Kette.", "Select effects on the left and drag them to the right. Apply saves the chain.");
        hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 0, 0, 10); DockPanel.SetDock(hint, Dock.Top); root.Children.Add(hint);
        var columns = new Grid(); columns.ColumnDefinitions.Add(new ColumnDefinition()); columns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); columns.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new DockPanel(); var leftHead = new StackPanel(); leftHead.Children.Add(new TextBlock { Text = UiLocalization.T("Verfügbare Effekte", "Available Effects"), FontSize = 16, FontWeight = FontWeights.SemiBold });
        search.Margin = new Thickness(0, 8, 0, 8); search.ToolTip = UiLocalization.T("Effekte suchen", "Search effects"); search.TextChanged += (_, _) => FilterCatalog(); leftHead.Children.Add(search);
        DockPanel.SetDock(leftHead, Dock.Top); left.Children.Add(leftHead); left.Children.Add(catalog); columns.Children.Add(left);
        var transfer = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8) }; AddButton(transfer, "→", AddSelected); Grid.SetColumn(transfer, 1); columns.Children.Add(transfer);
        var right = new DockPanel(); var rightHead = new StackPanel(); rightHead.Children.Add(new TextBlock { Text = UiLocalization.T("Effektkette · von oben nach unten", "Effect Chain · top to bottom"), FontSize = 16, FontWeight = FontWeights.SemiBold });
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        AddButton(tools, "↑", () => MoveSelected(-1)); AddButton(tools, "↓", () => MoveSelected(1));
        var bypassBox = new CheckBox { Content = UiLocalization.T("Kette umgehen", "Bypass chain"), IsChecked = bypass, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Foreground = Foreground };
        bypassBox.Click += (_, _) => { draftBypass = bypassBox.IsChecked == true; }; tools.Children.Add(bypassBox); rightHead.Children.Add(tools);
        DockPanel.SetDock(rightHead, Dock.Top); right.Children.Add(rightHead); right.Children.Add(chain); Grid.SetColumn(right, 2); columns.Children.Add(right); root.Children.Add(columns);
        catalog.MouseDoubleClick += (_, e) => { if (FindItem(e.OriginalSource as DependencyObject)?.Tag is not null) AddSelected(); };
        catalog.PreviewMouseLeftButtonDown += (_, e) => { draggedChoice = FindItem(e.OriginalSource as DependencyObject)?.Tag; dragStart = e.GetPosition(catalog); };
        catalog.PreviewMouseMove += (_, e) => { if (draggedChoice is not null && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(catalog) - dragStart).Length > 5) { var choice = draggedChoice; draggedChoice = null; DragDrop.DoDragDrop(catalog, new DataObject("WaveBench.EffectChoice", choice), DragDropEffects.Copy); } };
        chain.PreviewMouseLeftButtonDown += (_, e) => { draggedSlot = FindItem(e.OriginalSource as DependencyObject)?.Tag as Guid?; dragStart = e.GetPosition(chain); };
        chain.PreviewMouseMove += (_, e) => { if (draggedSlot is { } id && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(chain) - dragStart).Length > 5) { draggedSlot = null; DragDrop.DoDragDrop(chain, new DataObject("WaveBench.EffectSlot", id), DragDropEffects.Move); } };
        chain.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("WaveBench.EffectChoice") ? DragDropEffects.Copy : e.Data.GetDataPresent("WaveBench.EffectSlot") ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        chain.Drop += (_, e) =>
        {
            var item = FindItem(e.OriginalSource as DependencyObject); var index = item is null ? draft.Slots.Count : chain.Items.IndexOf(item);
            if (e.Data.GetData("WaveBench.EffectChoice") is { } choice) { draft.Add(choice); draft.Move(draft.Slots.Last().Id, index); }
            else if (e.Data.GetData("WaveBench.EffectSlot") is Guid id) draft.Move(id, index);
            e.Handled = true; Refresh();
        };
        Closing += OnClosing;
        Content = root; FilterCatalog(); Refresh();
    }
    private static void AddButton(Panel panel, string label, Action action)
    { var button = new Button { Content = label, MinWidth = label.Length > 3 ? 90 : 30 }; button.Click += (_, _) => action(); panel.Children.Add(button); }
    private static ListBoxItem? FindItem(DependencyObject? source)
    { while (source is not null) { if (source is ListBoxItem item) return item; source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source); } return null; }
    private static string Label(object choice) => choice is Vst3EffectDescriptor vst ? vst.DisplayName : NativeEffects.DisplayName((NativeEffectKind)choice);
    private void FilterCatalog()
    {
        catalog.Items.Clear();
        foreach (var choice in choices.Where(choice => Label(choice).Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
            catalog.Items.Add(new ListBoxItem { Content = Label(choice), Tag = choice, Padding = new Thickness(6) });
    }
    internal void AddSelected()
    { foreach (var item in catalog.SelectedItems.OfType<ListBoxItem>()) draft.Add(item.Tag); Refresh(); }
    private void MoveSelected(int direction)
    { if (chain.SelectedItem is ListBoxItem { Tag: Guid id } item) { draft.Move(id, chain.Items.IndexOf(item) + direction); Refresh(id); } }
    internal void ApplyDraft()
    {
        StopListening();
        try
        {
            if (!committed.SequenceEqual(draft.Slots) || committedBypass != draftBypass)
            {
                setEffects(draft.Slots); setBypass(draftBypass); publish();
                committed = draft.Slots.ToArray(); committedBypass = draftBypass;
            }
            hint.Text = UiLocalization.T("Effektkette übernommen.", "Effect chain applied.");
            if (closeAfterApply) Close();
        }
        catch (Exception exception)
        {
            hint.Text = UiLocalization.T("Effektkette konnte nicht gerendert werden: ", "Effect chain could not be rendered: ") + exception.Message;
            AppDialog.ShowError(this, exception.Message, UiLocalization.T("Effektkette anwenden", "Apply Effect Chain"));
        }
    }
    private void Listen()
    {
        try
        {
            StopListening(); setEffects(draft.Slots); setBypass(draftBypass); previewPublish(); play(); previewing = true;
            hint.Text = UiLocalization.T("Vorschau der zusammengestellten Kette. Übernehmen rendert die gesamte Kette als einen Audiobearbeitungsschritt.", "Previewing assembled chain. Apply renders the entire chain as a single audio edit step.");
        }
        catch (Exception exception)
        {
            try { stop(); } catch { }
            hint.Text = UiLocalization.T("Vorschau fehlgeschlagen: ", "Preview failed: ") + exception.Message;
            AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Effektvorschau", "Effect Preview"));
        }
    }
    private void StopListening()
    {
        stop(); livePreview?.Invoke(null);
        if (previewing) { setEffects(committed); setBypass(committedBypass); previewPublish(); previewing = false; }
    }
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!committed.SequenceEqual(draft.Slots) || committedBypass != draftBypass)
        {
            var answer = AppDialog.ConfirmYesNoCancel(this, UiLocalization.T("Änderungen an der Effektkette übernehmen?", "Apply changes to the effect chain?"), UiLocalization.T("Effektkette", "Effect Chain"));
            if (answer == MessageBoxResult.Cancel) { e.Cancel = true; return; }
            if (answer == MessageBoxResult.Yes) ApplyDraft();
        }
        StopListening();
    }
    private void Edit(TrackEffectSlot slot)
    {
        var dialog = new EffectDialog(this, slot.Kind, slot.Settings, trackMode: true);
        dialog.PreviewRequested += settings => { draft.Update(slot with { Settings = settings }); Listen(); };
        if (dialog.ShowDialog() == true) draft.Update(slot with { Settings = dialog.Settings });
        else draft.Update(slot);
        StopListening(); Refresh(slot.Id);
    }
    private void EditVst(TrackEffectSlot slot, bool adding)
    {
        if (slot.Vst is null) return;
        StopListening();
        try
        {
            var dialog = new VstPluginDialog(this, slot.Vst, rate, existingState: slot.VstState);
            dialog.LivePreviewRequested += (plugin, _, _, _) => livePreview?.Invoke(plugin);
            if (dialog.LoadErrorText is not null) dialog.ShowDialog();
            else if (dialog.ShowDialog() == true) draft.Update(slot with { VstState = dialog.ResultState });
        }
        catch (Exception exception) { AppDialog.ShowError(this, exception.Message, "VST3"); }
        StopListening(); Refresh(slot.Id);
    }
    private void Refresh(Guid? selected = null)
    {
        chain.Items.Clear();
        foreach (var slot in draft.Slots)
        {
            var row = new DockPanel { Margin = new Thickness(3) };
            var enabled = new CheckBox { IsChecked = slot.Enabled, VerticalAlignment = VerticalAlignment.Center, Foreground = Foreground, Margin = new Thickness(0, 0, 8, 0) };
            enabled.Click += (_, _) => draft.Update(slot with { Enabled = enabled.IsChecked == true }); row.Children.Add(enabled);
            var controls = new StackPanel { Orientation = Orientation.Horizontal };
            AddButton(controls, UiLocalization.T("Bearbeiten…", "Edit…"), () => { var current = draft.Slots.First(item => item.Id == slot.Id); if (current.Vst is not null) EditVst(current, false); else Edit(current); });
            AddButton(controls, "×", () => { draft.Remove(slot.Id); Refresh(); }); DockPanel.SetDock(controls, Dock.Right); row.Children.Add(controls);
            row.Children.Add(new TextBlock { Text = slot.Vst?.DisplayName ?? NativeEffects.DisplayName(slot.Kind), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var item = new ListBoxItem { Content = row, Tag = slot.Id, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(3) }; chain.Items.Add(item);
            if (slot.Id == selected) chain.SelectedItem = item;
        }
    }
}