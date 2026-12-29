using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

public partial class MainWindow
{
    private TextBox? projectNameEditor;
    private ProjectListItem? renamingProject;
    private bool projectRenameBusy;

    private void ProjectsRename_Click(object sender, RoutedEventArgs e) => BeginProjectRename();
    private void ProjectsList_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is ProjectListItem item)
            ProjectsList.SelectedItem = item;
    }
    private static T? ProjectChild<T>(DependencyObject root) where T : FrameworkElement
    {
        if (root is T child) return child;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            if (ProjectChild<T>(VisualTreeHelper.GetChild(root, index)) is { } result) return result;
        return null;
    }
    internal void BeginProjectRename()
    {
        if (projectRenameBusy || !ProjectIoAvailable() || ProjectsList.SelectedItem is not ProjectListItem item) return;
        CancelProjectRename();
        ProjectsList.ScrollIntoView(item); ProjectsList.UpdateLayout();
        if (ProjectsList.ItemContainerGenerator.ContainerFromItem(item) is not DependencyObject container ||
            ProjectChild<TextBox>(container) is not { } editor) return;
        renamingProject = item; projectNameEditor = editor;
        editor.Text = item.DisplayName; editor.Visibility = Visibility.Visible;
        editor.Focus(); editor.SelectAll();
    }
    private void CancelProjectRename()
    {
        var editor = projectNameEditor; projectNameEditor = null; renamingProject = null;
        if (editor is not null) editor.Visibility = Visibility.Collapsed;
    }
    private void ProjectNameEditor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; if (!projectRenameBusy) CancelProjectRename(); }
        else if (e.Key == Key.Enter) { e.Handled = true; UiAsyncRunner.FireAndForget(CommitProjectRenameAsync, nameof(ProjectNameEditor_KeyDown), this); }
    }
    private void ProjectNameEditor_LostFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        UiAsyncRunner.FireAndForget(CommitProjectRenameAsync, nameof(ProjectNameEditor_LostFocus), this);
    private async Task CommitProjectRenameAsync()
    {
        if (projectRenameBusy || projectNameEditor is not { } editor || renamingProject is not { } item) return;
        projectRenameBusy = true;
        try
        {
            await RenameListedProjectAsync(item.FullPath, editor.Text);
            CancelProjectRename();
        }
        catch (Exception exception)
        {
            HintText.Content = UiLocalization.GetResource("FileActions_CannotRenamePrefix") + exception.Message;
            editor.ToolTip = exception.Message; editor.Focus(); editor.SelectAll();
        }
        finally { projectRenameBusy = false; }
    }
    internal async Task RenameListedProjectAsync(string path, string name)
    {
        if (!ProjectIoAvailable() || clipEditSession is not null) throw new InvalidOperationException("Bitte die laufende Bearbeitung zuerst abschließen.");
        var active = string.Equals(multitrackProjectPath, path, StringComparison.OrdinalIgnoreCase);
        var target = await RunProjectIoAsync(async token =>
        {
            if (!active) return await ProjectStorage.RenameAsync(path, name, token);
            await projectWorkspace.RenameAsync(name, token); return projectWorkspace.Path!;
        });
        for (var index = 0; index < sessionProjectPaths.Count; index++)
            if (string.Equals(sessionProjectPaths[index], path, StringComparison.OrdinalIgnoreCase)) sessionProjectPaths[index] = target;
        RecordRecentProject(target);
        RefreshProjectsList(); RefreshEditingContext();
        ProjectsList.SelectedItem = ProjectsList.Items.OfType<ProjectListItem>()
            .FirstOrDefault(item => string.Equals(item.FullPath, target, StringComparison.OrdinalIgnoreCase));
        HintText.Content = UiLocalization.GetResource("MainWindow_Project_RenamedPrefix") + Path.GetFileNameWithoutExtension(target);
    }
}