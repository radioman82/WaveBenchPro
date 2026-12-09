using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class InstrumentPresetPanelTests
{
    [Fact]
    public void ActualControlsSaveSelectRenameAndRemoveWithoutUnrequestedPlayback()
    {
        var root = Path.Combine(Path.GetTempPath(), "wb-preset-panel-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var ui = new AudioControlThread();
            ui.Invoke(() =>
            {
                var library = new InstrumentPresetLibrary(InstrumentPresetLibraryTests.ClassId, root);
                var bass = InstrumentPresetLibraryTests.State(1); var pad = InstrumentPresetLibraryTests.State(2);
                library.Save("Bass", bass); library.Save("Pad", pad);
                byte[] current = bass;
                var playback = new List<bool>(); int stops = 0;
                InstrumentPresetPanel CreatePanel() => new(library, () => current, state => current = state, () => stops++, playback.Add);
                var panel = CreatePanel();
                var row = (WrapPanel)panel.Children[0];
                var combo = row.Children.OfType<ComboBox>().Single();
                var name = row.Children.OfType<TextBox>().Single();
                var automatic = row.Children.OfType<CheckBox>().Single();
                void Click(string title) => row.Children.OfType<Button>().Single(b => (string)b.Content == title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Empty(playback); // Merely opening the list must be silent.
                combo.SelectedIndex = 0;
                Assert.Equal(bass, current); Assert.Equal(new[] { true }, playback);
                automatic.IsChecked = false; combo.SelectedIndex = 1;
                Assert.Equal(pad, current); Assert.Equal(new[] { true, false }, playback);
                Assert.Equal(2, stops);
                name.Text = "Mein Pad"; Click("Klang merken");
                Assert.Equal(3, library.List().Count);
                Assert.Equal(2, playback.Count); // Saving/refreshing must not reload or play.
                current = bass; Click("Laden"); // Reloading the already selected favourite must also work.
                Assert.Equal(pad, current); Assert.Equal(3, playback.Count);
                name.Text = "Weiches Pad"; Click("Umbenennen");
                Assert.Contains(library.List(), e => e.Name == "Weiches Pad");
                Click("Entfernen"); Assert.Equal(2, library.List().Count); Assert.Equal(pad, current);
                var reopened = CreatePanel();
                Assert.Equal(2, ((WrapPanel)reopened.Children[0]).Children.OfType<ComboBox>().Single().Items.Count);
                Assert.Equal(3, playback.Count);

                var render = Environment.GetEnvironmentVariable("WAVEBENCH_PRESET_RENDER");
                if (!string.IsNullOrEmpty(render))
                {
                    var border = new Border { Background = new SolidColorBrush(Color.FromRgb(24, 26, 32)), Padding = new Thickness(14), Child = panel };
                    border.Measure(new Size(1000, 170)); border.Arrange(new Rect(0, 0, 1000, 170)); border.UpdateLayout();
                    var image = new RenderTargetBitmap(1000, 170, 96, 96, PixelFormats.Pbgra32); image.Render(border);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
                    Directory.CreateDirectory(Path.GetDirectoryName(render)!);
                    using var output = File.Create(render); encoder.Save(output);
                }
            });
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
