using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace WaveBenchPro
{
    public partial class McpServerWindow : Window
    {
        private const string ExamplePath = @"C:\Program Files\WaveBenchPro\WaveBenchPro.exe";
        private readonly string _actualPath;
        private readonly string[] _actualArgs;

        public McpServerWindow()
        {
            InitializeComponent();
            UiLocalization.ApplyDialogEn(this);
            if (UiLocalization.IsEnglish)
            {
                ToolsInfoText.Text =
                    "WaveBench provides 42 tools: including projects, audio analysis, samples, sample library, VST3 instruments, effects, Audio-Critic, and mixdown.\n" +
                    "Music styles are stored as editable Markdown files in skills/music next to the EXE. AI clients can list and load them via get_music_skill. Custom .md files are supported.\n" +
                    "Details and examples: docs/AI_SETUP.md and docs/McpTools.md in the program folder.";
            }

            var resolved = WaveBenchPro.Mcp.McpClientInstaller.ResolveServerCommand();
            _actualPath = resolved.Command;
            _actualArgs = resolved.Args;

            UseLocalPathCheckBox.IsChecked = true;
            UpdateDisplayPaths(_actualPath, _actualArgs);
        }

        private void PathToggle_Changed(object sender, RoutedEventArgs e)
        {
            var useLocal = UseLocalPathCheckBox.IsChecked == true;
            UpdateDisplayPaths(useLocal ? _actualPath : ExamplePath, useLocal ? _actualArgs : new[] { "--mcp" });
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
            SetStatus(UiLocalization.GetResource("McpServerWindow_CommandCopiedClipboard"));
        }

        private void CopyHermesCli_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(HermesCliBox.Text);
            SetStatus(UiLocalization.GetResource("McpServerWindow_HermesCLICommandCopied"));
        }

        private void CopyJson_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(JsonConfigBox.Text);
            SetStatus(UiLocalization.GetResource("McpServerWindow_JSONConfigurationCopiedClipboard"));
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void SetStatus(string message)
        {
            CopyStatusText.Text = $"✓ {message}";
        }
    }
}