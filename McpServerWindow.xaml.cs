using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace WellenEditor
{
    public partial class McpServerWindow : Window
    {
        private const string ExamplePath = @"C:\Program Files\WaveBenchPro\WaveBench.Mcp.exe";
        private readonly string _actualPath;
        private readonly string[] _actualArgs;

        public McpServerWindow()
        {
            InitializeComponent();
            UiLocalization.ApplyDialogEn(this);
            if (UiLocalization.IsEnglish)
            {
                ToolsInfoText.Text =
                    "WaveBench provides 33 tools: including projects, audio analysis, samples, sample library, VST3 instruments, effects, and mixdown.\n" +
                    "Music styles are stored as editable Markdown files in skills/music next to the EXE. AI clients can list and load them via get_music_skill. Custom .md files are supported.\n" +
                    "Details and examples: docs/AI_SETUP.md and docs/McpTools.md in the program folder.";
            }

            var resolved = WellenEditor.Mcp.McpClientInstaller.ResolveServerCommand();
            _actualPath = resolved.Command;
            _actualArgs = resolved.Args;

            UseLocalPathCheckBox.IsChecked = true;
            UpdateDisplayPaths(_actualPath, _actualArgs);
        }

        private void PathToggle_Changed(object sender, RoutedEventArgs e)
        {
            var useLocal = UseLocalPathCheckBox.IsChecked == true;
            UpdateDisplayPaths(useLocal ? _actualPath : ExamplePath, useLocal ? _actualArgs : Array.Empty<string>());
        }

        private void UpdateDisplayPaths(string exePath, string[] args)
        {
            var argsText = args.Length == 0 ? "" : " " + string.Join(" ", args);
            ExePathBox.Text = $"\"{exePath}\"{argsText}";
            var hermesArgs = args.Length == 0 ? "" : $" --args {string.Join(" ", args)}";
            HermesCliBox.Text = $"hermes mcp add wavebench --command \"{exePath}\"{hermesArgs}";

            var escapedPath = exePath.Replace("\\", "\\\\");
            var jsonArgs = args.Length == 0 ? "[]" : "[" + string.Join(", ", Array.ConvertAll(args, a => $"\"{a}\"")) + "]";
            JsonConfigBox.Text = $"{{\n  \"mcpServers\": {{\n    \"wavebench\": {{\n      \"command\": \"{escapedPath}\",\n      \"args\": {jsonArgs}\n    }}\n  }}\n}}";
        }

        private void CopyCommand_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(ExePathBox.Text);
            SetStatus(UiLocalization.T("Befehl in Zwischenablage kopiert!", "Command copied to clipboard!"));
        }

        private void CopyHermesCli_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(HermesCliBox.Text);
            SetStatus(UiLocalization.T("Hermes-CLI-Befehl in Zwischenablage kopiert!", "Hermes CLI command copied to clipboard!"));
        }

        private void CopyJson_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(JsonConfigBox.Text);
            SetStatus(UiLocalization.T("JSON-Konfiguration in Zwischenablage kopiert!", "JSON configuration copied to clipboard!"));
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void SetStatus(string message)
        {
            CopyStatusText.Text = $"✓ {message}";
        }
    }
}
