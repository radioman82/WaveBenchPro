using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace WellenEditor
{
    public partial class McpServerWindow : Window
    {
        private const string ExamplePath = @"C:\Pfad\zu\WaveBenchPro.exe";
        private readonly string _actualPath;

        public McpServerWindow()
        {
            InitializeComponent();

            _actualPath = Environment.ProcessPath 
                          ?? Process.GetCurrentProcess().MainModule?.FileName 
                          ?? Path.Combine(AppContext.BaseDirectory, "WaveBenchPro.exe");

            UseLocalPathCheckBox.IsChecked = true;
            UpdateDisplayPaths(_actualPath);
        }

        private void PathToggle_Changed(object sender, RoutedEventArgs e)
        {
            var useLocal = UseLocalPathCheckBox.IsChecked == true;
            UpdateDisplayPaths(useLocal ? _actualPath : ExamplePath);
        }

        private void UpdateDisplayPaths(string exePath)
        {
            ExePathBox.Text = $"\"{exePath}\" --mcp";
            HermesCliBox.Text = $"hermes mcp add wavebench --command \"{exePath}\" --args --mcp";

            var escapedPath = exePath.Replace("\\", "\\\\");
            JsonConfigBox.Text = $"{{\n  \"mcpServers\": {{\n    \"wavebench\": {{\n      \"command\": \"{escapedPath}\",\n      \"args\": [\"--mcp\"]\n    }}\n  }}\n}}";
        }

        private void CopyCommand_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(ExePathBox.Text);
            SetStatus("Befehl in Zwischenablage kopiert!");
        }

        private void CopyHermesCli_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(HermesCliBox.Text);
            SetStatus("Hermes-CLI-Befehl in Zwischenablage kopiert!");
        }

        private void CopyJson_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(JsonConfigBox.Text);
            SetStatus("JSON-Konfiguration in Zwischenablage kopiert!");
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void SetStatus(string message)
        {
            CopyStatusText.Text = $"✓ {message}";
        }
    }
}
