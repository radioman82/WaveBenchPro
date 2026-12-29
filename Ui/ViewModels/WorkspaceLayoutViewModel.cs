namespace WaveBenchPro;

/// <summary>
/// Presentation logic and observable state for workspace theme, language, active view mode,
/// and sidebar pane visibility/width. Free of WPF control/window/dialog dependencies.
/// </summary>
internal sealed class WorkspaceLayoutViewModel : ObservableObject
{
    public const double MinLeftPanesWidth = 64;
    public const double MaxLeftPanesWidth = 900;

    private bool darkTheme = true;
    private bool projectsPaneVisible = true;
    private bool filesPaneVisible = true;
    private double leftPanesWidth;
    private bool isMultitrackView;
    private string uiLanguage = "de";

    public bool DarkTheme
    {
        get => darkTheme;
        set => SetProperty(ref darkTheme, value);
    }

    public bool ProjectsPaneVisible
    {
        get => projectsPaneVisible;
        set => SetProperty(ref projectsPaneVisible, value);
    }

    public bool FilesPaneVisible
    {
        get => filesPaneVisible;
        set => SetProperty(ref filesPaneVisible, value);
    }

    public double LeftPanesWidth
    {
        get => leftPanesWidth;
        set => SetProperty(ref leftPanesWidth, NormalizeLeftPanesWidth(value));
    }

    public bool IsMultitrackView
    {
        get => isMultitrackView;
        set => SetProperty(ref isMultitrackView, value);
    }

    public string UiLanguage
    {
        get => uiLanguage;
        set
        {
            var normalized = string.Equals(value, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "de";
            SetProperty(ref uiLanguage, normalized);
        }
    }

    public void ToggleProjectsPane() => ProjectsPaneVisible = !ProjectsPaneVisible;
    public void ToggleFilesPane() => FilesPaneVisible = !FilesPaneVisible;
    public void SetTheme(bool dark) => DarkTheme = dark;

    public static double NormalizeLeftPanesWidth(double width) =>
        double.IsFinite(width) && width >= MinLeftPanesWidth
            ? Math.Clamp(width, MinLeftPanesWidth, MaxLeftPanesWidth)
            : 0;

    public double ComputeEffectiveLeftPanesWidth(bool isMultitrack)
    {
        var showProjects = projectsPaneVisible && isMultitrack;
        var showFiles = filesPaneVisible;
        var defaultWidth = isMultitrack
            ? (showProjects && showFiles ? 260 : showProjects || showFiles ? 192 : 64)
            : (showFiles ? 160 : 32);
        return (!showProjects && !showFiles) || leftPanesWidth <= 0 ? defaultWidth : leftPanesWidth;
    }

    public void LoadFromSettings(AppSettings settings)
    {
        DarkTheme = settings.DarkTheme;
        ProjectsPaneVisible = settings.ProjectsPaneVisible;
        FilesPaneVisible = settings.FilesPaneVisible;
        LeftPanesWidth = settings.LeftPanesWidth;
        UiLanguage = settings.UiLanguage;
    }

    public void ApplyToSettings(AppSettings settings)
    {
        settings.DarkTheme = DarkTheme;
        settings.ProjectsPaneVisible = ProjectsPaneVisible;
        settings.FilesPaneVisible = FilesPaneVisible;
        settings.LeftPanesWidth = LeftPanesWidth;
    }
}