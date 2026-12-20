using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WellenEditor;

/// <summary>Gebündelter „Über / Diagnose“-Dialog mit Version, Commit, crash.log-Pfad und Audio-Backend.</summary>
internal sealed class AboutDiagnosticsWindow : Window
{
    public AboutDiagnosticsWindow(Window? owner)
    {
        Owner = owner;
        Title = AppDialog.FormatTitle(UiLocalization.T("Über & Diagnose", "About & Diagnostics"));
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
            Text = UiLocalization.T(
                "Audio-Editor und Mehrspur-Sequenzer für Windows",
                "Audio Editor and Multitrack Sequencer for Windows"),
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
            Content = UiLocalization.T("Diagnoseinfo kopieren", "Copy Diagnostics"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        copyBtn.Click += (_, _) =>
        {
            Clipboard.SetText(BuildDiagnosticsSummary());
            statusText.Text = UiLocalization.T("Diagnoseinformationen in Zwischenablage kopiert.", "Diagnostics copied to clipboard.");
        };

        var logBtn = new Button
        {
            Content = UiLocalization.T("Log-Ordner öffnen", "Open Log Folder"),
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
            Content = UiLocalization.T("Problem melden (GitHub)", "Report Issue (GitHub)"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        issueBtn.Click += (_, _) =>
            Process.Start(new ProcessStartInfo(App.GitHubIssuesUrl) { UseShellExecute = true });

        var licenseBtn = new Button
        {
            Name = "LicenseNoticesButton",
            Content = UiLocalization.T("Lizenzhinweise", "License Notices"),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0)
        };
        licenseBtn.Click += (_, _) =>
        {
            var licensesDir = Path.Combine(AppContext.BaseDirectory, "licenses");
            if (Directory.Exists(licensesDir))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{licensesDir}\"") { UseShellExecute = true });
                statusText.Text = UiLocalization.T($"Lizenzordner geöffnet: {licensesDir}", $"Opened license folder: {licensesDir}");
            }
            else
            {
                AppDialog.ShowInfo(
                    this,
                    UiLocalization.T("Lizenzhinweise", "License Notices"),
                    BuildEmbeddedLicenseNotice());
            }
        };

        var closeBtn = new Button
        {
            Content = UiLocalization.T("Schließen", "Close"),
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
        var commit = plusIndex >= 0 && plusIndex + 1 < fullVersion.Length ? fullVersion[(plusIndex + 1)..] : UiLocalization.T("nicht eingebettet", "not embedded");
        var output = AudioHardwareSettings.Output;
        var input = AudioHardwareSettings.Input;
        var logExists = File.Exists(App.CrashLogPath);
        var logState = logExists
            ? UiLocalization.T($"vorhanden ({new FileInfo(App.CrashLogPath).Length} Bytes)", $"present ({new FileInfo(App.CrashLogPath).Length} bytes)")
            : UiLocalization.T("noch keine Abstürze protokolliert", "no crashes logged");

        return string.Join(Environment.NewLine,
        [
            $"Version:       {BuildIdentity.Version}",
            $"Commit/Build:  {commit}",
            $"Runtime:       {RuntimeInformation.FrameworkDescription} ({RuntimeInformation.OSArchitecture})",
            $"OS:            {RuntimeInformation.OSDescription}",
            $"{UiLocalization.T("UI-Sprache", "UI Language")}:    {(UiLocalization.IsEnglish ? "English (en)" : "Deutsch (de)")}",
            $"{UiLocalization.T("Audio-Ausgabe", "Audio Output")}: {output.Backend} ({output.DeviceId ?? UiLocalization.T("Windows-Standard", "Windows Default")})",
            $"{UiLocalization.T("Audio-Eingabe", "Audio Input")}: {input.Backend} ({input.DeviceId ?? UiLocalization.T("Windows-Standard", "Windows Default")})",
            $"crash.log:     {App.CrashLogPath} [{logState}]",
            $"GitHub Issues: {App.GitHubIssuesUrl}"
        ]);
    }

    internal static string BuildEmbeddedLicenseNotice() => string.Join(Environment.NewLine,
    [
        UiLocalization.T(
            "Eigener Code: MIT-Lizenz (LICENSE). Native Sidecar-DLLs: LGPL-2.1 (sndfile, mpg123/out123/syn123), LGPL-2.0 (libmp3lame) sowie BSD-3 (FLAC, Ogg, Vorbis, Opus).",
            "Own code: MIT License (LICENSE). Native sidecar DLLs: LGPL-2.1 (sndfile, mpg123/out123/syn123), LGPL-2.0 (libmp3lame), and BSD-3 (FLAC, Ogg, Vorbis, Opus)."),
        UiLocalization.T(
            "Sidecar-DLLs neben WaveBenchPro.exe sind durch ABI-kompatible Builds austauschbar; die MIT-Lizenz beschränkt weder Änderung noch Reverse Engineering zum Debuggen.",
            "Sidecar DLLs beside WaveBenchPro.exe may be replaced with ABI-compatible builds; the MIT License does not restrict modification or reverse engineering for debugging."),
        UiLocalization.T(
            $"Quellarchive & schriftliches 3-Jahres-Angebot: licenses/SOURCE_OFFER.md & licenses/sources/ (oder {App.GitHubIssuesUrl}).",
            $"Source archives & written 3-year offer: licenses/SOURCE_OFFER.md & licenses/sources/ (or {App.GitHubIssuesUrl}).")
    ]);
}
