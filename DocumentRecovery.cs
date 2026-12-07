namespace WellenEditor;

internal static class DocumentRecovery
{
    internal static async Task SaveAsync(AudioDocument document, Guid identity, CancellationToken token, string? root = null)
    {
        var title = "Datei: " + document.DisplayName;
        var project = MultitrackProject.Restore(document.SampleRate, 120, title.Length > 256 ? title[..256] : title);
        project.RestoreRecoveryIdentity(identity);
        project.Add(document); project.Tracks[0].Name = "Einzeldatei";
        await ProjectRecovery.SaveAsync(project, document.SourcePath, token, root, standalone: true);
    }
}
