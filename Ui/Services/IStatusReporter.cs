namespace WaveBenchPro;

/// <summary>Decoupled status reporting interface so ViewModels never write to WPF controls directly.</summary>
internal interface IStatusReporter
{
    string HintText { get; }
    string HardwareStatusText { get; }
    void ReportHint(string message);
    void ReportHardwareStatus(string message);
}

internal sealed class StatusReporter : ObservableObject, IStatusReporter
{
    private string hintText = string.Empty;
    private string hardwareStatusText = string.Empty;

    public string HintText
    {
        get => hintText;
        private set => SetProperty(ref hintText, value);
    }

    public string HardwareStatusText
    {
        get => hardwareStatusText;
        private set => SetProperty(ref hardwareStatusText, value);
    }

    public void ReportHint(string message) => HintText = message ?? string.Empty;

    public void ReportHardwareStatus(string message) => HardwareStatusText = message ?? string.Empty;
}