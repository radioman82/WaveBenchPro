namespace WellenEditor;

internal static class StandaloneSaveNaming
{
    // A generated document can contain an extension before a descriptive suffix.
    internal static string WaveBaseName(string displayName) =>
        displayName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? displayName[..^4] : displayName;
}
