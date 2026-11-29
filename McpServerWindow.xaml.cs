using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;

namespace WellenEditor
{
    public partial class McpServerWindow : Window
    {
        private readonly string _exePath;

        public McpServerWindow()
        {
            InitializeComponent();

            _exePath = Environment.ProcessPath 
                       ?? Process.GetCurrentProcess().MainModule?.FileName 
                       ?? Path.Combine(AppContext.BaseDirectory, "WaveBenchPro.exe");

            ExePathBox.Text = $"\"{_exePath}\" --mcp";
            HermesCliBox.Text = $"hermes mcp add wavebench --command \"{_exePath}\" --args --mcp";

            var escapedPath = _exePath.Replace("\\", "\\\\");
            JsonConfigBox.Text = $"{{\n  \"wavebench\": {{\n    \"command\": \"{escapedPath}\",\n    \"args\": [\"--mcp\"]\n  }}\n}}";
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
