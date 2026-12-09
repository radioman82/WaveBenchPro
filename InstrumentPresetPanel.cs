using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace WellenEditor;

internal static class InstrumentPresetActions
{
    internal static void Apply(InstrumentPresetLibrary library, Guid id, Func<byte[]?> capture, Action<byte[]> restore)
    {
        var next = library.Load(id); // Validate before touching the plugin.
        var previous = capture() ?? throw new InvalidOperationException("Der aktuelle Klang konnte nicht gesichert werden.");
        try { restore(next); }
        catch (Exception loadError)
        {
            try { restore(previous); }
            catch (Exception rollbackError)
            {
                throw new AggregateException("Klangwechsel fehlgeschlagen. Der vorherige Klang konnte nicht wiederhergestellt werden. Bitte das Instrument erneut öffnen.", loadError, rollbackError);
            }
            throw new InvalidOperationException("Klangwechsel fehlgeschlagen. Der vorherige Klang wurde wiederhergestellt.", loadError);
        }
    }
}

/// <summary>Compact favourites row, independent of any vendor's factory browser.</summary>
internal sealed class InstrumentPresetPanel : StackPanel
{
    private readonly InstrumentPresetLibrary library;
    private readonly Func<byte[]?> capture;
    private readonly Action<byte[]> restore;
    private readonly Action stop;
    private readonly Action<bool> resume;
    private readonly ComboBox choices = new() { MinWidth = 210, MaxWidth = 290, DisplayMemberPath = "Name", IsTextSearchEnabled = true, Margin = new Thickness(0, 0, 6, 4) };
    private readonly TextBox name = new() { Width = 150, MaxLength = 120, Text = "Mein Klang", Margin = new Thickness(0, 0, 6, 4), ToolTip = "Name für den Klang in deiner persönlichen Liste" };
    private readonly CheckBox automatic = new() { Content = "Bei Auswahl vorhören", IsChecked = true, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 4) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray, FontSize = 11 };
    private bool refreshing;

    internal InstrumentPresetPanel(InstrumentPresetLibrary library, Func<byte[]?> capture, Action<byte[]> restore,
        Action stop, Action<bool> resume)
    {
        this.library = library; this.capture = capture; this.restore = restore; this.stop = stop; this.resume = resume;
        Margin = new Thickness(0, 0, 0, 8);
        var row = new WrapPanel();
        row.Children.Add(new TextBlock { Text = "Eigene Klänge:", Foreground = Brushes.White, Margin = new Thickness(0, 4, 6, 4) });
        row.Children.Add(choices);
        AddButton(row, "Laden", () => Try(() => Load(Selected())), "Ausgewählten Klang erneut laden, auch nach Änderungen im Plugin.");
        row.Children.Add(name);
        AddButton(row, "Klang merken", Remember, "Speichert den aktuellen Instrumentenzustand als neuen Listeneintrag; bei HALion einschließlich der belegten Slots.");
        AddButton(row, "Importieren…", Import, "Einzelne .vstpreset-Datei für dieses Instrument hinzufügen.");
        AddButton(row, "Umbenennen", Rename);
        AddButton(row, "Entfernen", Remove, "Entfernt nur den Listeneintrag. Bereits gespeicherte Projekte behalten ihren Klang.");
        row.Children.Add(automatic);
        Children.Add(row); Children.Add(status);
        choices.SelectionChanged += (_, _) =>
        {
            if (!refreshing && choices.SelectedItem is InstrumentPresetEntry entry) Load(entry);
        };
        Try(() => Refresh(null));
    }
    private static void AddButton(Panel panel, string title, Action action, string? tooltip = null)
    {
        var button = new Button { Content = title, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(8, 3, 8, 3), ToolTip = tooltip };
        button.Click += (_, _) => action(); panel.Children.Add(button);
    }
    private void Refresh(Guid? selected)
    {
        var items = library.List();
        refreshing = true;
        try { choices.ItemsSource = items; choices.SelectedItem = items.FirstOrDefault(e => e.Id == selected); }
        finally { refreshing = false; }
        SetStatus(items.Count == 0 ? "Noch keine eigenen Klänge. Im Instrument einen Sound laden, benennen und mit „Klang merken“ hinzufügen." : $"{items.Count} eigene Klänge. Auswählen zum Laden; zum Suchen die Anfangsbuchstaben tippen.");
    }
    private void Remember() => Try(() =>
    {
        var state = capture() ?? throw new InvalidOperationException("Das Instrument hat keinen Klangzustand geliefert.");
        var entry = library.Save(name.Text, state);
        Refresh(entry.Id); name.Text = entry.Name;
        SetStatus($"„{entry.Name}“ gemerkt. Die Liste bleibt nach dem Neustart erhalten.");
    });
    private void Import() => Try(() =>
    {
        var dialog = new OpenFileDialog { Title = "Instrumentenklang hinzufügen", Filter = "VST3-Preset|*.vstpreset", Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        var entry = library.Import(dialog.FileName);
        Refresh(entry.Id); Load(entry);
    });
    private void Rename() => Try(() =>
    {
        var entry = Selected(); library.Rename(entry.Id, name.Text); Refresh(entry.Id);
        SetStatus("Klangname geändert.");
    });
    private void Remove() => Try(() =>
    {
        var entry = Selected(); library.Remove(entry.Id); Refresh(null);
        SetStatus("Aus der Liste entfernt. Der aktuelle Klang bleibt im Instrument geladen.");
    });
    private InstrumentPresetEntry Selected() => choices.SelectedItem as InstrumentPresetEntry
        ?? throw new InvalidOperationException("Bitte zuerst einen Klang aus der Liste auswählen.");
    private void Load(InstrumentPresetEntry entry)
    {
        bool loaded = false;
        try
        {
            stop();
            InstrumentPresetActions.Apply(library, entry.Id, capture, restore);
            loaded = true; name.Text = entry.Name;
            resume(automatic.IsChecked == true);
            SetStatus($"„{entry.Name}“ geladen.");
        }
        catch (Exception ex)
        {
            SetStatus((loaded ? "Klang geladen, aber Vorhören fehlgeschlagen: " : "") + ex.Message, error: true);
            if (ex is not AggregateException)
                try { resume(false); } catch { }
        }
    }
    private void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) { SetStatus(ex.Message, error: true); }
    }
    private void SetStatus(string text, bool error = false)
    { status.Text = text; status.Foreground = error ? Brushes.OrangeRed : Brushes.LightGray; }
}
