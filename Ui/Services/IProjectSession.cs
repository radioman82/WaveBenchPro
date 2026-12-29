namespace WaveBenchPro;

/// <summary>
/// Shared session facade between the GUI (<see cref="MainWindow"/>) and <c>McpServer</c>.
/// Eliminates direct <c>MainWindow</c> / WPF <c>Dispatcher</c> dependencies from MCP tools.
/// </summary>
internal interface IProjectSession
{
    MultitrackProject CurrentProject { get; }
    ProjectWorkspace SharedWorkspace { get; }
    Task<T> InvokeOnSessionAsync<T>(Func<Task<T>> action);
    Task<T> InvokeOnSessionAsync<T>(Func<T> action);
    Task<bool> PrepareSharedEditAsync();
    void RefreshSharedEdit(IEnumerable<AudioDocument> adoptedDocuments);
    void RefreshUi();
    void AddDocument(AudioDocument document);
    void Play();
    void Stop();
}