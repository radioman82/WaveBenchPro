using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WellenEditor;

/// <summary>
/// Vollständig lokalisierter Dialog „Projekt speichern unter“ / „Portables Projekt speichern unter“.
/// Ersetzt den nativen Windows-SaveFileDialog, dessen Beschriftungen und Überschreiben-Abfrage
/// unabhängig von der App-Sprache immer in der Betriebssystemsprache erscheinen.
/// </summary>
internal sealed class ProjectSaveAsDialog : Window
{
    private readonly TextBox directoryBox;
    private readonly ListBox entriesList;
    private readonly TextBox nameBox;
    private readonly TextBlock errorText;
    private string currentDirectory;
    private bool shownAsDialog;

    /// <summary>Optionaler Ersatz für die modale Überschreiben-Bestätigung (für Tests).</summary>
    internal Func<Window, string, bool>? OverwriteConfirmed { get; set; }

    internal string? SelectedPath { get; private set; }

    internal string DirectoryPath { get => directoryBox.Text; set => directoryBox.Text = value; }
    internal string FileName { get => nameBox.Text; set => nameBox.Text = value; }

    internal ProjectSaveAsDialog(Window? owner, string initialDirectory, string initialFileName, bool portable)
    {
        if (owner is not null) Owner = owner;
        Title = UiLocalization.T(
            portable ? "Portables Projekt speichern unter…" : "Projekt speichern unter…",
            portable ? "Save Portable Project As…" : "Save Project As…");
        Width = 580;
        Height = 470;
        MinWidth = 440;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        currentDirectory = Directory.Exists(initialDirectory)
            ? Path.GetFullPath(initialDirectory)
            : Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // folder label
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // folder row
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // entries label
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // entries list
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // file name label
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // file name box
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // type + error
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // buttons

        var folderLabel = new TextBlock
        {
            Text = UiLocalization.T("Ordner:", "Folder:"),
            Margin = new Thickness(0, 0, 0, 4)
        };
        Grid.SetRow(folderLabel, 0);
        root.Children.Add(folderLabel);

        var folderRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var upButton = new Button
        {
            Content = "↑",
            Width = 32,
            ToolTip = UiLocalization.T("Übergeordneter Ordner", "Parent folder"),
            Margin = new Thickness(6, 0, 0, 0)
        };
        DockPanel.SetDock(upButton, Dock.Right);
        folderRow.Children.Add(upButton);

        var refreshButton = new Button
        {
            Content = UiLocalization.T("Aktualisieren", "Refresh"),
            MinWidth = 100,
            Margin = new Thickness(6, 0, 0, 0)
        };
        DockPanel.SetDock(refreshButton, Dock.Right);
        folderRow.Children.Add(refreshButton);

        directoryBox = new TextBox { Text = currentDirectory, VerticalContentAlignment = VerticalAlignment.Center };
        folderRow.Children.Add(directoryBox);
        Grid.SetRow(folderRow, 1);
        root.Children.Add(folderRow);

        var entriesLabel = new TextBlock
        {
            Text = UiLocalization.T("Vorhandene Projekte und Ordner:", "Existing projects and folders:"),
            Margin = new Thickness(0, 0, 0, 4)
        };
        Grid.SetRow(entriesLabel, 2);
        root.Children.Add(entriesLabel);

        entriesList = new ListBox { Margin = new Thickness(0, 0, 0, 10) };
        Grid.SetRow(entriesList, 3);
        root.Children.Add(entriesList);

        var nameLabel = new TextBlock
        {
            Text = UiLocalization.T("Dateiname:", "File name:"),
            Margin = new Thickness(0, 0, 0, 4)
        };
        Grid.SetRow(nameLabel, 4);
        root.Children.Add(nameLabel);

        nameBox = new TextBox { Text = initialFileName, VerticalContentAlignment = VerticalAlignment.Center };
        Grid.SetRow(nameBox, 5);
        root.Children.Add(nameBox);

        var infoStack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        infoStack.Children.Add(new TextBlock
        {
            Text = UiLocalization.T("Dateityp: WaveBench-Projekt (*.wbproj)", "Save as type: WaveBench Project (*.wbproj)"),
            Foreground = TryFindResource("Muted") as Brush ?? Brushes.Gray
        });
        errorText = new TextBlock
        {
            Foreground = Brushes.Firebrick,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        };
        infoStack.Children.Add(errorText);
        Grid.SetRow(infoStack, 6);
        root.Children.Add(infoStack);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var saveButton = new Button
        {
            Content = UiLocalization.T("Speichern", "Save"),
            MinWidth = 110,
            Margin = new Thickness(4, 0, 0, 0),
            IsDefault = true
        };
        var cancelButton = new Button
        {
            Content = UiLocalization.T("Abbrechen", "Cancel"),
            MinWidth = 100,
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true
        };
        buttons.Children.Add(saveButton);
        buttons.Children.Add(cancelButton);
        Grid.SetRow(buttons, 7);
        root.Children.Add(buttons);
        Content = root;

        upButton.Click += (_, _) => NavigateToParent();
        refreshButton.Click += (_, _) => NavigateTo(directoryBox.Text);
        directoryBox.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) NavigateTo(directoryBox.Text); };
        entriesList.SelectionChanged += (_, _) =>
        {
            if (entriesList.SelectedItem is EntryRow row && !row.IsDirectory)
                nameBox.Text = row.Name;
        };
        entriesList.MouseDoubleClick += (_, _) =>
        {
            if (entriesList.SelectedItem is not EntryRow row) return;
            if (row.IsDirectory) NavigateTo(Path.Combine(currentDirectory, row.Name));
            else nameBox.Text = row.Name;
        };
        saveButton.Click += (_, _) => CommitSave();

        RefreshEntries();
    }

    private sealed record EntryRow(string Name, bool IsDirectory)
    {
        public override string ToString() => IsDirectory ? $"[{Name}]" : Name;
    }

    private void NavigateToParent()
    {
        try
        {
            var parent = Directory.GetParent(currentDirectory);
            if (parent is not null) NavigateTo(parent.FullName);
        }
        catch (Exception exception) { errorText.Text = exception.Message; }
    }

    private void NavigateTo(string target)
    {
        errorText.Text = string.Empty;
        try
        {
            var full = Path.GetFullPath(target);
            if (!Directory.Exists(full))
            {
                errorText.Text = UiLocalization.T("Der Zielordner existiert nicht.", "The target folder does not exist.");
                return;
            }
            currentDirectory = full;
            directoryBox.Text = full;
            RefreshEntries();
        }
        catch (Exception exception) { errorText.Text = UiLocalization.T("Ungültiger Ordnerpfad.", "Invalid folder path.") + " " + exception.Message; }
    }

    private void RefreshEntries()
    {
        entriesList.Items.Clear();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(currentDirectory).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                entriesList.Items.Add(new EntryRow(Path.GetFileName(dir), true));
            foreach (var file in Directory.EnumerateFiles(currentDirectory, "*.wbproj").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                entriesList.Items.Add(new EntryRow(Path.GetFileName(file), false));
        }
        catch (Exception exception) { errorText.Text = exception.Message; }
    }

    internal void CommitSave()
    {
        errorText.Text = string.Empty;
        var directory = directoryBox.Text.Trim();
        if (!Directory.Exists(directory))
        {
            errorText.Text = UiLocalization.T("Der Zielordner existiert nicht.", "The target folder does not exist.");
            return;
        }
        var name = nameBox.Text.Trim();
        if (name.Length == 0)
        {
            errorText.Text = UiLocalization.T("Bitte einen Dateinamen angeben.", "Please specify a file name.");
            return;
        }
        if (!name.EndsWith(".wbproj", StringComparison.OrdinalIgnoreCase)) name += ".wbproj";
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            errorText.Text = UiLocalization.T("Ungültiger Dateiname.", "Invalid file name.");
            return;
        }
        string fullPath;
        try { fullPath = Path.GetFullPath(Path.Combine(directory, name)); }
        catch (Exception exception) { errorText.Text = UiLocalization.T("Ungültiger Dateiname.", "Invalid file name.") + " " + exception.Message; return; }

        if (File.Exists(fullPath) || Directory.Exists(fullPath))
        {
            var confirmed = OverwriteConfirmed is not null
                ? OverwriteConfirmed(this, fullPath)
                : LocalizedOverwriteConfirmation.Confirm(this, Path.GetFileName(fullPath));
            if (!confirmed) return;
        }
        SelectedPath = fullPath;
        if (shownAsDialog) DialogResult = true;
        Close();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        shownAsDialog = true;
        base.OnContentRendered(e);
    }

    internal static bool ConfirmReplace(Window? owner, string fileName) =>
        LocalizedOverwriteConfirmation.Confirm(owner, fileName);
}

/// <summary>Lokalisierte Überschreiben-Abfrage mit englischen/deutschen Schaltflächen unabhängig von der Windows-Sprache.</summary>
internal sealed class LocalizedOverwriteConfirmation : Window
{
    internal LocalizedOverwriteConfirmation(Window? owner, string fileName)
    {
        if (owner is not null) Owner = owner;
        Title = UiLocalization.T("Speichern unter", "Save As");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var root = new StackPanel { Margin = new Thickness(20) };
        var message = new TextBlock
        {
            Text = UiLocalization.T(
                $"„{fileName}“ existiert bereits.\nMöchten Sie es ersetzen?",
                $"\"{fileName}\" already exists.\nDo you want to replace it?"),
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(message);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0)
        };
        var yes = new Button
        {
            Content = UiLocalization.T("Ja", "Yes"),
            MinWidth = 90,
            Margin = new Thickness(4, 0, 0, 0),
            IsDefault = true
        };
        var no = new Button
        {
            Content = UiLocalization.T("Nein", "No"),
            MinWidth = 90,
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true
        };
        yes.Click += (_, _) => { Confirmed = true; DialogResult = true; Close(); };
        no.Click += (_, _) => { Confirmed = false; DialogResult = false; Close(); };
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        root.Children.Add(buttons);
        Content = root;
    }

    internal bool Confirmed { get; private set; }

    internal static bool Confirm(Window? owner, string fileName)
    {
        var dialog = new LocalizedOverwriteConfirmation(owner, fileName);
        return dialog.ShowDialog() == true && dialog.Confirmed;
    }
}
