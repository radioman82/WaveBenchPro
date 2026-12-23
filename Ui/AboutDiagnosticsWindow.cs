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
        Title = AppDialog.FormatTitle(UiLocalization.GetResource("AboutDiagnos_fa729c4f"));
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
            Text = UiLocalization.GetResource("AboutDiagnos_d191cff1"),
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
            Content = UiLocalization.GetResource("AboutDiagnos_1426c049"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        copyBtn.Click += (_, _) =>
        {
            Clipboard.SetText(BuildDiagnosticsSummary());
            statusText.Text = UiLocalization.GetResource("AboutDiagnos_35887e0d");
        };

        var logBtn = new Button
        {
            Content = UiLocalization.GetResource("AboutDiagnos_c74c679b"),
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
            Content = UiLocalization.GetResource("AboutDiagnos_bf11c7e9"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        issueBtn.Click += (_, _) =>
            Process.Start(new ProcessStartInfo(App.GitHubIssuesUrl) { UseShellExecute = true });

        var licenseBtn = new Button
        {
            Name = "LicenseNoticesButton",
            Content = UiLocalization.GetResource("AboutDiagnos_081afefd"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        licenseBtn.Click += (_, _) =>
        {
            var licensesDir = Path.Combine(AppContext.BaseDirectory, "licenses");
            if (Directory.Exists(licensesDir))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{licensesDir}\"") { UseShellExecute = true });
                statusText.Text = UiLocalization.Format("AboutDiagnos_0c24ca7e", licensesDir);
            }
            else
            {
                AppDialog.ShowInfo(
                    this,
                    UiLocalization.GetResource("AboutDiagnos_081afefd"),
                    BuildEmbeddedLicenseNotice());
            }
        };

        var closeBtn = new Button
        {
            Content = UiLocalization.GetResource("AboutDiagnos_44424b18"),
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
        var commit = plusIndex >= 0 && plusIndex + 1 < fullVersion.Length ? fullVersion[(plusIndex + 1)..] : UiLocalization.GetResource("AboutDiagnos_3d4dd8c5");
        var output = AudioHardwareSettings.Output;
        var input = AudioHardwareSettings.Input;
        var logExists = File.Exists(App.CrashLogPath);
        var logState = logExists
            ? UiLocalization.Format("AboutDiagnos_912968f7", new FileInfo(App.CrashLogPath).Length)
            : UiLocalization.GetResource("AboutDiagnos_59fab601");

        return string.Join(Environment.NewLine,
        [
            $"Version:       {BuildIdentity.Version}",
            $"Commit/Build:  {commit}",
            $"Runtime:       {RuntimeInformation.FrameworkDescription} ({RuntimeInformation.OSArchitecture})",
            $"OS:            {RuntimeInformation.OSDescription}",
            $"{UiLocalization.GetResource("AboutDiagnos_654f7258")}:    {(UiLocalization.IsEnglish ? "English (en)" : "Deutsch (de)")}",
            $"{UiLocalization.GetResource("AboutDiagnos_548064a1")}: {output.Backend} ({output.DeviceId ?? UiLocalization.GetResource("AboutDiagnos_b7cb42c1")})",
            $"{UiLocalization.GetResource("AboutDiagnos_febabc88")}: {input.Backend} ({input.DeviceId ?? UiLocalization.GetResource("AboutDiagnos_b7cb42c1")})",
            $"crash.log:     {App.CrashLogPath} [{logState}]",
            $"GitHub Issues: {App.GitHubIssuesUrl}"
        ]);
    }

    internal static string BuildEmbeddedLicenseNotice() => string.Join(Environment.NewLine,
    [
        UiLocalization.GetResource("AboutDiagnos_17e3070c"),
        UiLocalization.GetResource("AboutDiagnos_93e336f2"),
        UiLocalization.Format("AboutDiagnos_6976fce9", App.GitHubIssuesUrl)
    ]);
}