using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace WaveBenchPro;

internal enum WelcomeAction
{
    Skip,
    OpenAudioFile,
    NewMultitrackProject,
    OpenProject,
    OpenDemoProject
}

/// <summary>Überspringbarer Einstiegsdialog für den ersten Start mit optionaler Sprach- und Audio-Einrichtung.</summary>
internal sealed class WelcomeWindow : Window
{
    private readonly CheckBox dontShowBox = new();
    private readonly TextBlock titleText = new() { FontSize = 20, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock subtitleText = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 14) };
    private readonly Button openAudioBtn = new() { HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8) };
    private readonly Button newProjectBtn = new() { HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8) };
    private readonly Button openProjectBtn = new() { HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8) };
    private readonly Button demoProjectBtn = new() { HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 14) };
    private readonly Button hardwareBtn = new() { Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button languageBtn = new() { Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button skipBtn = new() { IsCancel = true, MinWidth = 96 };
    private readonly Action<string>? onLanguageChanged;
    private readonly Action? onOpenAudioHardware;

    internal WelcomeAction SelectedAction { get; private set; } = WelcomeAction.Skip;
    internal bool DontShowAgain => dontShowBox.IsChecked == true;

    internal WelcomeWindow(Window owner, bool hideOnStartup, Action<string>? onLanguageChanged = null, Action? onOpenAudioHardware = null)
    {
        Owner = owner;
        this.onLanguageChanged = onLanguageChanged;
        this.onOpenAudioHardware = onOpenAudioHardware;

        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = UiTheme.Brush("Surface");
        Foreground = UiTheme.Brush("Text");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        dontShowBox.IsChecked = hideOnStartup;
        dontShowBox.Margin = new Thickness(0, 0, 0, 12);
        subtitleText.Foreground = UiTheme.Brush("Muted");

        openAudioBtn.Click += (_, _) => Choose(WelcomeAction.OpenAudioFile);
        newProjectBtn.Click += (_, _) => Choose(WelcomeAction.NewMultitrackProject);
        openProjectBtn.Click += (_, _) => Choose(WelcomeAction.OpenProject);
        demoProjectBtn.Click += (_, _) => Choose(WelcomeAction.OpenDemoProject);
        skipBtn.Click += (_, _) => Choose(WelcomeAction.Skip);

        hardwareBtn.Click += (_, _) => this.onOpenAudioHardware?.Invoke();
        languageBtn.Click += (_, _) =>
        {
            var next = UiLocalization.IsEnglish ? "de" : "en";
            this.onLanguageChanged?.Invoke(next);
            ApplyTexts();
        };

        var root = new StackPanel { Margin = new Thickness(20) };
        root.Children.Add(titleText);
        root.Children.Add(subtitleText);
        root.Children.Add(openAudioBtn);
        root.Children.Add(newProjectBtn);
        root.Children.Add(openProjectBtn);
        root.Children.Add(demoProjectBtn);
        root.Children.Add(dontShowBox);

        var footer = new DockPanel();
        var leftTools = new StackPanel { Orientation = Orientation.Horizontal };
        leftTools.Children.Add(languageBtn);
        leftTools.Children.Add(hardwareBtn);
        DockPanel.SetDock(leftTools, Dock.Left);
        footer.Children.Add(leftTools);

        DockPanel.SetDock(skipBtn, Dock.Right);
        skipBtn.HorizontalAlignment = HorizontalAlignment.Right;
        footer.Children.Add(skipBtn);
        root.Children.Add(footer);

        Content = root;
        ApplyTexts();
    }

    private void Choose(WelcomeAction action)
    {
        SelectedAction = action;
        DialogResult = true;
        Close();
    }

    private void ApplyTexts()
    {
        Title = UiLocalization.GetResource("WelcomeWindow_WelcomeWaveBenchPro");
        titleText.Text = UiLocalization.GetResource("WelcomeWindow_WelcomeWaveBenchPro");
        subtitleText.Text = UiLocalization.GetResource("WelcomeWindow_ChooseHowStartAudio");

        openAudioBtn.Content = UiLocalization.GetResource("WelcomeWindow_EditAudioFileOpen");
        newProjectBtn.Content = UiLocalization.GetResource("WelcomeWindow_NewMultitrackProjectStart");
        openProjectBtn.Content = UiLocalization.GetResource("WelcomeWindow_OpenProjectLoadExisting");
        demoProjectBtn.Content = UiLocalization.GetResource("WelcomeWindow_OpenDemoProjectAudition");

        dontShowBox.Content = UiLocalization.GetResource("WelcomeWindow_DonTShowThis");
        languageBtn.Content = UiLocalization.IsEnglish ? "Sprache: Deutsch" : "Language: English";
        hardwareBtn.Content = UiLocalization.GetResource("WelcomeWindow_AudioHardware");
        skipBtn.Content = UiLocalization.GetResource("WelcomeWindow_Skip");

        AutomationProperties.SetName(openAudioBtn, openAudioBtn.Content.ToString());
        AutomationProperties.SetName(newProjectBtn, newProjectBtn.Content.ToString());
        AutomationProperties.SetName(openProjectBtn, openProjectBtn.Content.ToString());
        AutomationProperties.SetName(demoProjectBtn, demoProjectBtn.Content.ToString());
        AutomationProperties.SetName(skipBtn, skipBtn.Content.ToString());
    }
}