using System.IO;
using System.Windows;
using System.Windows.Controls;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

[Collection("UiLocalization")]
public sealed class ProjectSaveAsDialogTests
{
    [Theory]
    [InlineData("de", false, "Projekt speichern unter…", "Dateiname:", "Speichern", "Abbrechen", "WaveBench-Projekt (*.wbproj)")]
    [InlineData("en", false, "Save Project As…", "File name:", "Save", "Cancel", "WaveBench Project (*.wbproj)")]
    [InlineData("de", true, "Portables Projekt speichern unter…", "Dateiname:", "Speichern", "Abbrechen", "WaveBench-Projekt (*.wbproj)")]
    [InlineData("en", true, "Save Portable Project As…", "File name:", "Save", "Cancel", "WaveBench Project (*.wbproj)")]
    public void SaveProjectAsDialogUsesActiveUiLanguage(string language, bool portable,
        string expectedTitle, string expectedNameLabel, string expectedSave, string expectedCancel, string expectedType)
    {
        OnSta(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            var directory = Path.Combine(Path.GetTempPath(), "wb-saveas-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                UiLocalization.CurrentLanguage = language;
                var dialog = new ProjectSaveAsDialog(null, directory, "My Song.wbproj", portable);
                var texts = CollectTexts(dialog).ToArray();

                Assert.Equal(expectedTitle, dialog.Title);
                Assert.Contains(expectedNameLabel, texts);
                Assert.Contains(expectedSave, texts);
                Assert.Contains(expectedCancel, texts);
                Assert.Contains(texts, t => t.Contains(expectedType, StringComparison.Ordinal));
                Assert.DoesNotContain("Speichern unter", texts);
                dialog.Close();
            }
            finally
            {
                UiLocalization.CurrentLanguage = previousLanguage;
                Directory.Delete(directory, recursive: true);
            }
        });
    }

    [Theory]
    [InlineData("de", "existiert bereits", "Möchten Sie es ersetzen?", "Ja", "Nein")]
    [InlineData("en", "already exists", "Do you want to replace it?", "Yes", "No")]
    public void OverwriteConfirmationUsesActiveUiLanguage(string language,
        string expectedExists, string expectedQuestion, string expectedYes, string expectedNo)
    {
        OnSta(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            try
            {
                UiLocalization.CurrentLanguage = language;
                var dialog = new LocalizedOverwriteConfirmation(null, "Demo.wbproj");
                var texts = CollectTexts(dialog).ToArray();

                Assert.Equal(language == "en" ? "Save As" : "Speichern unter", dialog.Title);
                Assert.Contains(texts, t => t.Contains(expectedExists, StringComparison.Ordinal));
                Assert.Contains(texts, t => t.Contains(expectedQuestion, StringComparison.Ordinal));
                Assert.Contains(expectedYes, texts);
                Assert.Contains(expectedNo, texts);
                dialog.Close();
            }
            finally { UiLocalization.CurrentLanguage = previousLanguage; }
        });
    }

    [Theory]
    [InlineData("de", "Der Zielordner existiert nicht.")]
    [InlineData("en", "The target folder does not exist.")]
    public void SaveAsDialogShowsLocalizedValidationError(string language, string expectedError)
    {
        OnSta(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            try
            {
                UiLocalization.CurrentLanguage = language;
                var dialog = new ProjectSaveAsDialog(null, Path.GetTempPath(), "Demo.wbproj", false)
                {
                    DirectoryPath = Path.Combine(Path.GetTempPath(), "wb-missing-" + Guid.NewGuid().ToString("N"))
                };
                dialog.CommitSave();
                Assert.Null(dialog.SelectedPath);
                Assert.Contains(expectedError, CollectTexts(dialog));
                dialog.Close();
            }
            finally { UiLocalization.CurrentLanguage = previousLanguage; }
        });
    }

    [Fact]
    public void SaveAsDialogAddsExtensionAndRespectsOverwriteDecision()
    {
        OnSta(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            var directory = Path.Combine(Path.GetTempPath(), "wb-saveas-commit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var existing = Path.Combine(directory, "Existing.wbproj");
            File.WriteAllText(existing, "{}");
            try
            {
                UiLocalization.CurrentLanguage = "en";
                var declined = new ProjectSaveAsDialog(null, directory, "Existing", false)
                {
                    OverwriteConfirmed = (_, _) => false
                };
                declined.CommitSave();
                Assert.Null(declined.SelectedPath);
                declined.Close();

                var accepted = new ProjectSaveAsDialog(null, directory, "Existing", false)
                {
                    OverwriteConfirmed = (_, _) => true
                };
                accepted.CommitSave();
                Assert.Equal(existing, accepted.SelectedPath);
                accepted.Close();

                var fresh = new ProjectSaveAsDialog(null, directory, "New Project", true);
                fresh.CommitSave();
                Assert.Equal(Path.Combine(directory, "New Project.wbproj"), fresh.SelectedPath);
                fresh.Close();
            }
            finally
            {
                UiLocalization.CurrentLanguage = previousLanguage;
                Directory.Delete(directory, recursive: true);
            }
        });
    }

    private static IEnumerable<string> CollectTexts(DependencyObject root)
    {
        if (root is TextBlock tb && !string.IsNullOrWhiteSpace(tb.Text)) yield return tb.Text;
        if (root is Button button && button.Content is string content && !string.IsNullOrWhiteSpace(content)) yield return content;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var text in CollectTexts(child)) yield return text;
    }

    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw error;
    }
}
