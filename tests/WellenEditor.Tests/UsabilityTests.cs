using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace WellenEditor.Tests;

public sealed class UsabilityTests
{
    [Theory]
    [InlineData("flac")]
    [InlineData("ogg")]
    [InlineData("mp3")]
    public async Task CompressedAudioReallyDecodesAndRoundTripsIntoPortableProject(string format)
    {
        var root = Path.Combine(Path.GetTempPath(), "wb-formats-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var source = AudioDocument.FromSamples(Enumerable.Range(0,44100).Select(i => .2f * MathF.Sin(i * 2 * MathF.PI * 440 / 44100)).ToArray(), 1, 44100);
            var file = Path.Combine(root, "tone." + format);
            if (format == "flac") source.SaveAsFlac(file); else if (format == "ogg") source.SaveAsOgg(file); else source.SaveAsMp3(file);
            using var decoded = AudioDocument.Load(file);
            Assert.InRange(decoded.FrameCount, 43000, 47000); Assert.Contains(decoded.Samples, s => Math.Abs(s) > .05);
            var project = new MultitrackProject(); project.Add(decoded);
            await ProjectStorage.SaveAsync(Path.Combine(root,"test.wbproj"),project,ProjectSaveMode.Portable,CancellationToken.None);
            var load = await ProjectStorage.LoadReferenceAsync(Path.Combine(root,"test.wbproj"),CancellationToken.None);
            Assert.Equal(decoded.FrameCount,load.Project.Tracks[0].Clips[0].SourceFrameCount);
            foreach(var doc in load.Documents) doc.Dispose();
        }
        finally { Directory.Delete(root,true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GlobalMuteSoloPreservesOtherStateAndUndoesAsOneAction(bool solo)
    {
        using var audio = AudioDocument.FromSamples(new float[100],1,44100);
        using var workspace = new ProjectWorkspace(); var project = new MultitrackProject(); project.Add(audio); project.Add(audio);
        project.Tracks[0].Muted = true; project.Tracks[1].Solo = true; workspace.SetProject(project);
        workspace.ExecuteProject(new("set_all_track_state",Payload:new ProjectWorkspace.SetAllTrackStatePayload(solo,true)));
        Assert.All(project.Tracks,t => Assert.True(solo?t.Solo:t.Muted));
        workspace.Undo(); Assert.True(workspace.Project.Tracks[0].Muted); Assert.False(workspace.Project.Tracks[1].Muted);
        Assert.False(workspace.Project.Tracks[0].Solo); Assert.True(workspace.Project.Tracks[1].Solo);
        workspace.Redo(); Assert.All(workspace.Project.Tracks,t => Assert.True(solo?t.Solo:t.Muted));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MinimumZoomStillFitsActualTrackHeaderContent(bool expanded)
    {
        using var ui = new AudioControlThread(); ui.Invoke(() =>
        {
            var project = new MultitrackProject(); var track = project.AddEmptyTrack(); track.Expanded = expanded;
            var view = new SequencerView(); view.SetProject(project);
            for(int i=0;i<15;i++)view.ZoomVertical(.8);
            view.Measure(new Size(900,600)); view.Arrange(new Rect(0,0,900,600));view.UpdateLayout();
            var heads=(StackPanel)typeof(SequencerView).GetField("heads",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(view)!;
            var header=(Border)heads.Children[1];
            Assert.True(header.Height>=header.Child.DesiredSize.Height,$"Header {header.Height}, content {header.Child.DesiredSize.Height}");
            view.SelectAllClips(); Assert.Empty(view.SelectedClips);
        });
    }

    [Fact]
    public void MultitrackGroupsIndependentOpenFilesUnderCollapsedExpander()
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            var window = new MainWindow();
            var projectSource = AudioDocument.FromSamples(new float[128], 1, 44100, "projekt.wav");
            var standalone = AudioDocument.FromSamples(new float[128], 1, 44100, "eigenstaendig.wav");
            try
            {
                var openDocs = (List<AudioDocument>)typeof(MainWindow).GetField("openDocuments", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                openDocs.Add(projectSource);
                openDocs.Add(standalone);
                var project = (MultitrackProject)typeof(MainWindow).GetProperty("multitrack", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                project.Add(projectSource);
                Assert.IsAssignableFrom<FrameworkElement>(window.FindName("MultitrackPanel")).Visibility = Visibility.Visible;
                typeof(MainWindow).GetMethod("RefreshFileList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, null);

                var fileList = Assert.IsType<ListBox>(window.FindName("FileList"));
                var expander = Assert.IsType<Expander>(window.FindName("OtherOpenFilesExpander"));
                var otherList = Assert.IsType<ListBox>(window.FindName("OtherOpenFilesList"));
                Assert.Single(fileList.Items);
                Assert.Equal(Visibility.Visible, expander.Visibility);
                Assert.False(expander.IsExpanded);
                Assert.Single(otherList.Items);
            }
            finally
            {
                window.Close();
                projectSource.Dispose();
                standalone.Dispose();
            }
        });
    }

    [Fact]
    public void MetronomeClickMixesAudiblePulsesWhenEnabled()
    {
        using var silence = AudioDocument.FromSamples(new float[44100], 1, 44100);
        var project = new MultitrackProject();
        project.Add(silence);
        var provider = new MultitrackWaveProvider(project, extendForRecording: true);
        provider.ConfigurePlayback(0, 44100, loop: false);
        provider.MetronomeEnabled = true;

        var buffer = new byte[44100 * 8];
        var read = provider.Read(buffer, 0, buffer.Length);
        Assert.Equal(buffer.Length, read);
        var floats = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buffer);
        Assert.Contains(floats.ToArray(), s => Math.Abs(s) > 0.1f);
    }
}
