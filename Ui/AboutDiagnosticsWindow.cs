using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Gebündelter „Über / Diagnose“-Dialog mit Version, Commit, crash.log-Pfad und Audio-Backend.</summary>
internal sealed class AboutDiagnosticsWindow : Window
{
    public AboutDiagnosticsWindow(Window? owner)
    {
        Owner = owner;
        Title = AppDialog.FormatTitle(UiLocalization.GetResource("AboutDiagnostics_AboutDiagnostics"));
        Width = 640;
        MinWidth = 540;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = UiTheme.Brush("Surface");
        Foreground = UiTheme.Brush("Text");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12;

        var root = new DockPanel { Margin = new Thickness(18) };

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(header, Dock.Top);
        header.Children.Add(new TextBlock
        {
            Text = $"WaveBench Pro {BuildIdentity.Version}",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush("AccentLight")
        });
        header.Children.Add(new TextBlock
        {
            Text = UiLocalization.GetResource("AboutDiagnostics_AudioEditorMultitrackSequencer"),
            Foreground = UiTheme.Brush("Muted"),
            Margin = new Thickness(0, 2, 0, 0)
        });
        root.Children.Add(header);

        var statusText = new TextBlock
        {
            Foreground = UiTheme.Brush("AccentLight"),
            Margin = new Thickness(0, 6, 0, 6),
            TextWrapping = TextWrapping.Wrap
        };

        var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        footer.Children.Add(statusText);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var copyBtn = new Button
        {
            Content = UiLocalization.GetResource("AboutDiagnostics_CopyDiagnostics"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        copyBtn.Click += (_, _) =>
        {
            Clipboard.SetText(BuildDiagnosticsSummary());
            statusText.Text = UiLocalization.GetResource("AboutDiagnostics_DiagnosticsCopiedClipboard");
        };

        var logBtn = new Button
        {
            Content = UiLocalization.GetResource("AboutDiagnostics_OpenLogFolder"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        logBtn.Click += (_, _) =>
        {
            var dir = Path.GetDirectoryName(App.CrashLogPath)!;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        };

        var issueBtn = new Button
        {
            Content = UiLocalization.GetResource("AboutDiagnostics_ReportIssueGitHub"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        issueBtn.Click += (_, _) =>
            Process.Start(new ProcessStartInfo(App.GitHubIssuesUrl) { UseShellExecute = true });

        var licenseBtn = new Button
        {
            Name = "LicenseNoticesButton",
            Content = UiLocalization.GetResource("AboutDiagnostics_LicenseNotices"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        licenseBtn.Click += (_, _) =>
        {
            var licensesDir = Path.Combine(AppContext.BaseDirectory, "licenses");
            if (Directory.Exists(licensesDir))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{licensesDir}\"") { UseShellExecute = true });
                statusText.Text = UiLocalization.Format("AboutDiagnostics_OpenedLicenseFolder", licensesDir);
            }
            else
            {
                AppDialog.ShowInfo(
                    this,
                    UiLocalization.GetResource("AboutDiagnostics_LicenseNotices"),
                    BuildEmbeddedLicenseNotice());
            }
        };

        var closeBtn = new Button
        {
            Content = UiLocalization.GetResource("AboutDiagnostics_Close"),
            Width = 95,
            Padding = new Thickness(10, 5, 10, 5),
            IsDefault = true,
            IsCancel = true
        };
        closeBtn.Click += (_, _) => Close();

        buttons.Children.Add(copyBtn);
        buttons.Children.Add(logBtn);
        buttons.Children.Add(issueBtn);
        buttons.Children.Add(licenseBtn);
        buttons.Children.Add(closeBtn);
        footer.Children.Add(buttons);
        root.Children.Add(footer);

        var licenseBox = new TextBlock
        {
            Text = BuildEmbeddedLicenseNotice(),
            TextWrapping = TextWrapping.Wrap,
            Foreground = UiTheme.Brush("Muted"),
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(licenseBox, Dock.Bottom);
        root.Children.Add(licenseBox);

        var infoBox = new TextBox
        {
            Text = BuildDiagnosticsSummary(),
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            Padding = new Thickness(10),
            Background = UiTheme.Brush("WaveSurface"),
            Foreground = UiTheme.Brush("Text"),
            BorderBrush = UiTheme.Brush("Line")
        };
        root.Children.Add(infoBox);

        Content = root;
    }

    internal static string BuildDiagnosticsSummary()
    {
        var fullVersion = BuildIdentity.InformationalVersion;
        var plusIndex = fullVersion.IndexOf('+');
        var commit = plusIndex >= 0 && plusIndex + 1 < fullVersion.Length ? fullVersion[(plusIndex + 1)..] : UiLocalization.GetResource("AboutDiagnostics_NotEmbedded");
        var output = AudioHardwareSettings.Output;
        var input = AudioHardwareSettings.Input;
        var logExists = File.Exists(App.CrashLogPath);
        var logState = logExists
            ? UiLocalization.Format("AboutDiagnostics_PresentBytes", new FileInfo(App.CrashLogPath).Length)
            : UiLocalization.GetResource("AboutDiagnostics_NoCrashesLogged");

        return string.Join(Environment.NewLine,
        [
            $"Version:       {BuildIdentity.Version}",
            $"Commit/Build:  {commit}",
            $"Runtime:       {RuntimeInformation.FrameworkDescription} ({RuntimeInformation.OSArchitecture})",
            $"OS:            {RuntimeInformation.OSDescription}",
            $"{UiLocalization.GetResource("AboutDiagnostics_UILanguage")}:    {UiLocalization.GetResource("AboutDiagnostics_LanguageValue")}",
            $"{UiLocalization.GetResource("AboutDiagnostics_AudioOutput")}: {output.Backend} ({output.DeviceId ?? UiLocalization.GetResource("AboutDiagnostics_WindowsDefault")})",
            $"{UiLocalization.GetResource("AboutDiagnostics_AudioInput")}: {input.Backend} ({input.DeviceId ?? UiLocalization.GetResource("AboutDiagnostics_WindowsDefault")})",
            $"crash.log:     {App.CrashLogPath} [{logState}]",
            $"GitHub Issues: {App.GitHubIssuesUrl}"
        ]);
    }

    internal static string BuildEmbeddedLicenseNotice() => string.Join(Environment.NewLine,
    [
        UiLocalization.GetResource("AboutDiagnostics_OwnCodeMITLicense"),
        UiLocalization.GetResource("AboutDiagnostics_SidecarDLLsBesideWaveBenchPro"),
        UiLocalization.Format("AboutDiagnostics_SourceArchivesWritten3", App.GitHubIssuesUrl)
    ]);
}