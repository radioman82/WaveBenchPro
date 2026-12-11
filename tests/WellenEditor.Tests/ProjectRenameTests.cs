using System.IO;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class ProjectRenameTests
{
    [Theory]
    [InlineData("")]
    [InlineData("../outside")]
    [InlineData("a\\b")]
    [InlineData("CON")]
    [InlineData("bad.")]
    public void InvalidNamesCannotLeaveTheProjectDirectory(string name) =>
        Assert.Throws<ArgumentException>(() => ProjectRename.TargetPath(@"C:\projects\old.wbproj", name));

    [Fact]
    public async Task RenamePortableProjectRetainsRelativeAssetsIdentityAndPendingEditsWithUndo()
    {
        var root = Path.Combine(Path.GetTempPath(), "wb-rename-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        audio.DisplayName = "Test sample";
        using var workspace = new ProjectWorkspace();
        try
        {
            var oldPath = Path.Combine(root, "Old.wbproj");
            workspace.ExecuteProject(new("import_audio", Payload: new ProjectWorkspace.ImportAudioPayload(new[] { audio }, null, 0)));
            await workspace.SaveAsync(oldPath, ProjectSaveMode.Portable, CancellationToken.None);
            var before = ProjectFileFormat.Parse(await File.ReadAllBytesAsync(oldPath));
            var asset = before.Sources[0].Path; var id = workspace.Project.Id;
            workspace.ExecuteProject(new("add_track")); Assert.True(workspace.IsDirty); Assert.True(workspace.CanUndo);
            await workspace.RenameAsync("New Name.wbproj", CancellationToken.None);
            var target = Path.Combine(root, "New Name.wbproj");
            Assert.Equal(target, workspace.Path); Assert.False(File.Exists(oldPath)); Assert.True(workspace.IsDirty);
            Assert.Equal(2, workspace.Project.Tracks.Count); Assert.Equal("New Name", workspace.Project.Name);
            var after = ProjectFileFormat.Parse(await File.ReadAllBytesAsync(target));
            Assert.Equal(ProjectFileFormat.Serialize(before with { Name = "New Name" }), ProjectFileFormat.Serialize(after));
            Assert.Equal(asset, after.Sources[0].Path); Assert.True(File.Exists(Path.Combine(root, asset)));
            var reopened = await ProjectStorage.LoadReferenceAsync(target, CancellationToken.None);
            Assert.Equal(id, reopened.Project.Id); Assert.Single(reopened.Project.Tracks); Assert.Equal("New Name", reopened.Project.Name);
            foreach (var doc in reopened.Documents) doc.Dispose();
            workspace.Undo(); Assert.Single(workspace.Project.Tracks); Assert.Equal("New Name", workspace.Project.Name);
            workspace.Redo(); Assert.Equal(2, workspace.Project.Tracks.Count); Assert.Equal("New Name", workspace.Project.Name);
            await workspace.SaveAsync(target, ProjectSaveMode.Portable, CancellationToken.None); Assert.False(workspace.IsDirty);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task CollisionAndCancellationLeaveBothFilesUnchangedAndWorkspaceUsable()
    {
        var root = Path.Combine(Path.GetTempPath(), "wb-rename-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var workspace = new ProjectWorkspace();
        try
        {
            var original = Path.Combine(root, "Old.wbproj"); var existing = Path.Combine(root, "Taken.wbproj");
            await workspace.SaveAsync(original, ProjectSaveMode.Reference, CancellationToken.None);
            await File.WriteAllTextAsync(existing, "must stay"); var bytes = await File.ReadAllBytesAsync(original);
            await Assert.ThrowsAsync<IOException>(() => workspace.RenameAsync("Taken", CancellationToken.None));
            Assert.Equal(bytes, await File.ReadAllBytesAsync(original)); Assert.Equal("must stay", await File.ReadAllTextAsync(existing));
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => workspace.RenameAsync("Cancelled", cancel.Token));
            Assert.Equal(original, workspace.Path); Assert.False(workspace.IsBusy); Assert.False(workspace.IsDirty);
            await workspace.RenameAsync("old", CancellationToken.None); // case-only rename on Windows
            Assert.Equal("old", workspace.Project.Name); Assert.True(File.Exists(workspace.Path));
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
