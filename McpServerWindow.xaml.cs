using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace WaveBenchPro
{
    public partial class McpServerWindow : Window
    {
        private const string ExamplePath = @"C:\Program Files\WaveBenchPro\WaveBenchPro.exe";
        private string _actualPath = ExamplePath;
        private string[] _actualArgs = new[] { "--mcp" };

        public McpServerWindow()
        {
            InitializeComponent();
            UiLocalization.ApplyDialogEn(this);
            ToolsetLabel.Text = UiLocalization.GetResource("McpServerWindow_ToolsetLabel");
            ToolsetFullItem.Content = UiLocalization.GetResource("McpServerWindow_ToolsetFull");
            ToolsetProducerItem.Content = UiLocalization.GetResource("McpServerWindow_ToolsetProducer");
            ToolsetCoreItem.Content = UiLocalization.GetResource("McpServerWindow_ToolsetCore");

            UseLocalPathCheckBox.IsChecked = true;
            UpdateToolsetDisplay();
        }

        private WaveBench.Mcp.McpToolset SelectedToolset()
        {
            var tag = (ToolsetComboBox?.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string;
            return WaveBench.Mcp.McpServer.ParseToolset(tag);
        }

        private void UpdateToolsetDisplay()
        {
            if (ToolsInfoText is null || ExePathBox is null) return;
            var toolset = SelectedToolset();
            ToolsInfoText.Text = UiLocalization.Format(
                "McpServerWindow_ToolsInfo",
                WaveBench.Mcp.McpServer.GetRegisteredToolCount(toolset));

            var resolved = WaveBenchPro.Mcp.McpClientInstaller.ResolveServerCommand(toolset);
            _actualPath = resolved.Command;
            _actualArgs = resolved.Args;

            var useLocal = UseLocalPathCheckBox?.IsChecked == true;
            var exampleArgs = toolset == WaveBench.Mcp.McpToolset.Full
                ? new[] { "--mcp" }
                : new[] { "--mcp", "--toolset", toolset.ToString().ToLowerInvariant() };
            UpdateDisplayPaths(useLocal ? _actualPath : ExamplePath, useLocal ? _actualArgs : exampleArgs);
        }

        private void ToolsetComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
            => UpdateToolsetDisplay();

        private void PathToggle_Changed(object sender, RoutedEventArgs e)
            => UpdateToolsetDisplay();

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