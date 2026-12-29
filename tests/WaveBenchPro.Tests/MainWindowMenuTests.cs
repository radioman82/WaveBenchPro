using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

[Collection("UiLocalization")]
public sealed class MainWindowMenuTests
{
    [Fact]
    public void MainMenusAreGroupedAndDuplicateViewActionsAreGone()
    {
        OnSta(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            var window = new MainWindow();
            try
            {
                window.SetUiLanguage("de", persist: false);
                var menu = Assert.IsType<Menu>(window.FindName("MainMenu"));
                Assert.Equal(new[] { "_Datei", "_Bearbeiten", "_Projekt", "_Ansicht", "_Effekte", "_Werkzeuge", "_Hilfe" },
                    menu.Items.OfType<MenuItem>().Select(item => item.Header).ToArray());

                var items = Descendants(menu).ToArray();
                Assert.Single(items, item => Equals(item.Header, "Spektrogramm"));
                Assert.Single(items, item => Equals(item.Header, "Stereo-Pegelanzeige"));
                Assert.Single(items, item => Equals(item.Header, "Audioanalyse…"));
                Assert.Single(items, item => Equals(item.Header, "Projekt-Master-Effekte…"));
                Assert.All(items.Where(item => item.Items.Count == 0 && item.IsEnabled),
                    item => Assert.False(string.IsNullOrWhiteSpace(item.ToolTip as string), $"Tooltip fehlt: {item.Header}"));

                var waveformMenu = Assert.IsType<ContextMenu>(window.TryFindResource("WaveformContextMenu"));
                var waveformItems = waveformMenu.Items.OfType<MenuItem>().ToArray();
                Assert.DoesNotContain(waveformItems, item => Equals(item.Header, "Audiodatei öffnen..."));
                Assert.DoesNotContain(waveformItems, item => Equals(item.Header, "Neue Audiodatei"));
                Assert.Contains(waveformItems, item => Equals(item.Header, "Einfügen"));
            }
            finally { UiLocalization.CurrentLanguage = previousLanguage; window.Close(); }
        });
    }

    [Fact]
    public void SaveCommandsAndSelectionActionsFollowTheActiveView()
    {
        OnSta(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            var window = new MainWindow();
            var document = AudioDocument.CreateEmpty();
            try
            {
                window.SetUiLanguage("de", persist: false);
                window.ActiveDocumentForTest = document;
                window.RefreshMenuStateForTest();

                var documentSave = Assert.IsType<MenuItem>(window.FindName("DocumentSaveMenuItem"));
                var projectSave = Assert.IsType<MenuItem>(window.FindName("ProjectSaveMenuItem"));
                Assert.True(documentSave.IsEnabled);
                Assert.False(projectSave.IsEnabled);
                Assert.False(Assert.IsType<MenuItem>(window.FindName("ProjectSavePortableMenuItem")).IsEnabled);
                Assert.Equal("Strg+S", documentSave.InputGestureText);
                Assert.Equal(string.Empty, projectSave.InputGestureText);
                Assert.False(FindMenuItem(Assert.IsType<Menu>(window.FindName("MainMenu")), "Auf Auswahl kürzen").IsEnabled);
                Assert.Equal(Visibility.Visible, Assert.IsType<MenuItem>(window.FindName("EditEffectRackMenuItem")).Visibility);
                Assert.True(Assert.IsType<MenuItem>(window.FindName("EditEffectRackMenuItem")).IsEnabled);
                Assert.Equal(Visibility.Visible, Assert.IsType<Button>(window.FindName("EditEffectRackButton")).Visibility);

                Assert.IsAssignableFrom<FrameworkElement>(window.FindName("MultitrackPanel")).Visibility = Visibility.Visible;
                window.RefreshMenuStateForTest();
                Assert.False(documentSave.IsEnabled);
                Assert.True(projectSave.IsEnabled);
                Assert.True(Assert.IsType<MenuItem>(window.FindName("ProjectSavePortableMenuItem")).IsEnabled);
                Assert.Equal(string.Empty, documentSave.InputGestureText);
                Assert.Equal("Strg+S", projectSave.InputGestureText);
                Assert.False(FindMenuItem(Assert.IsType<Menu>(window.FindName("MainMenu")), "Auf Auswahl kürzen").IsEnabled);

                var effectsMenu = Assert.IsType<MenuItem>(window.FindName("EditEffectsMenu"));
                Assert.True(effectsMenu.IsEnabled);
                Assert.Equal(Visibility.Collapsed, Assert.IsType<MenuItem>(window.FindName("EditAmplitudeMenuItem")).Visibility);
                Assert.Equal(Visibility.Visible, Assert.IsType<MenuItem>(window.FindName("TrackEffectsMenuItem")).Visibility);
                Assert.Equal(Visibility.Visible, Assert.IsType<MenuItem>(window.FindName("MultitrackMasterEffectsMenuItem")).Visibility);
                Assert.True(Assert.IsType<MenuItem>(window.FindName("MultitrackMasterEffectsMenuItem")).IsEnabled);

                var browserMenu = Assert.IsType<MenuItem>(window.FindName("BrowserMenuItem"));
                var vstBrowser = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("VstBrowser"));
                var wasVisible = vstBrowser.Visibility == Visibility.Visible;
                Assert.Equal(wasVisible, browserMenu.IsChecked);
                browserMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.Equal(!wasVisible, vstBrowser.Visibility == Visibility.Visible);
                Assert.Equal(!wasVisible, browserMenu.IsChecked);
                browserMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.Equal(wasVisible, vstBrowser.Visibility == Visibility.Visible);
            }
            finally
            {
                UiLocalization.CurrentLanguage = previousLanguage;
                window.Close();
                document.Dispose();
            }
        });
    }

    private static MenuItem FindMenuItem(ItemsControl root, string header) =>
        Descendants(root).First(item => Equals(item.Header, header));

    private static IEnumerable<MenuItem> Descendants(ItemsControl root)
    {
        foreach (var item in root.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in Descendants(item)) yield return child;
        }
    }

    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception exception) { error = exception; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "WPF-Menütest blieb hängen.");
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void UiLanguageSwitchesMenusTooltipsAndMenuStateLive()
    {
        OnSta(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            var window = new MainWindow();
            var document = AudioDocument.CreateEmpty();
            try
            {
                window.ActiveDocumentForTest = document;
                window.SetUiLanguage("en", persist: false);

                var menu = Assert.IsType<Menu>(window.FindName("MainMenu"));
                Assert.Equal(new[] { "_File", "_Edit", "_Project", "_View", "_Effects", "_Tools", "_Help" },
                    menu.Items.OfType<MenuItem>().Select(item => item.Header).ToArray());

                var documentSave = Assert.IsType<MenuItem>(window.FindName("DocumentSaveMenuItem"));
                Assert.True(documentSave.IsEnabled);
                Assert.Equal("Ctrl+S", documentSave.InputGestureText);
                Assert.True(Assert.IsType<MenuItem>(window.FindName("EnglishLanguageMenuItem")).IsChecked);
                Assert.False(Assert.IsType<MenuItem>(window.FindName("GermanLanguageMenuItem")).IsChecked);
                Assert.False(FindMenuItem(menu, "Trim to Selection").IsEnabled);

                var items = Descendants(menu).ToArray();
                Assert.All(items.Where(item => item.Items.Count == 0 && item.IsEnabled),
                    item => Assert.False(string.IsNullOrWhiteSpace(item.ToolTip as string), $"Tooltip missing: {item.Header}"));
                Assert.Equal("Playback stopped.", UiLocalization.GetResource("Status_PlaybackStopped"));
                Assert.Equal("Project saved: demo.wbproj", UiLocalization.GetResource("MainWindow_Project_SavedPrefix") + "demo.wbproj");
                Assert.Equal("WaveBench Pro – Preview", AppDialog.FormatTitle("Preview"));
                Assert.Contains("crash.log", AppDialog.AppendErrorHelp("Boom"));
                var diag = AboutDiagnosticsWindow.BuildDiagnosticsSummary();
                Assert.Contains("Version:", diag);
                Assert.Contains("crash.log:", diag);
                Assert.Contains("Audio Output:", diag);
                var instExpander = Assert.IsType<Expander>(window.FindName("InstrumentCategory"));
                var fxExpander = Assert.IsType<Expander>(window.FindName("EffectCategory"));
                Assert.Equal("Instruments", instExpander.Header);
                Assert.Equal("Effects", fxExpander.Header);
                Assert.IsNotType<string>(instExpander.Content);
                Assert.IsType<ListBox>(fxExpander.Content);
            }
            finally
            {
                window.SetUiLanguage(previousLanguage, persist: false);
                window.Close();
                document.Dispose();
            }
        });
    }

    [Fact]
    public void EditingContextAndCommandBindingsAreSynchronized()
    {
        OnSta(() =>
        {
            var window = new MainWindow();
            try
            {
                var bound = window.CommandBindings.Cast<System.Windows.Input.CommandBinding>()
                    .Select(b => b.Command)
                    .ToList();
                Assert.Contains(System.Windows.Input.ApplicationCommands.Undo, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.Redo, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.Cut, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.Copy, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.Paste, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.Delete, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.SelectAll, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.Save, bound);
                Assert.Contains(System.Windows.Input.ApplicationCommands.SaveAs, bound);

                var editCtx = window.CaptureEditingContext();
                Assert.Equal(EditingViewKind.EditView, editCtx.ActiveView);
                Assert.False(editCtx.CanExecute(EditingCommandKind.Cut));
                Assert.False(editCtx.CanExecute(EditingCommandKind.SelectAll));

                window.MultitrackViewButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                window.HintText.Content = "Custom Hint";
                window.UpdateUndoRedoState();
                Assert.Equal("Custom Hint", window.HintText.Content);

                var multiCtx = window.CaptureEditingContext();
                Assert.Equal(EditingViewKind.MultitrackView, multiCtx.ActiveView);
                Assert.True(multiCtx.CanExecute(EditingCommandKind.Save));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void UiLocalizationReverseSwitchRestoresGermanMenusAndStatus()
    {
        OnSta(() =>
        {
            var window = new MainWindow();
            var previousLanguage = UiLocalization.CurrentLanguage;
            try
            {
                window.SetUiLanguage("en", persist: false);
                Assert.Equal("_File", ((MenuItem)window.MainMenu.Items[0]).Header);
                window.HintText.Content = UiLocalization.GetResource("Status_PlaybackStopped");
                Assert.Equal("Playback stopped.", window.HintText.Content);

                window.SetUiLanguage("de", persist: false);
                Assert.Equal("_Datei", ((MenuItem)window.MainMenu.Items[0]).Header);
                Assert.Equal("Oberfläche auf Deutsch umgestellt.", window.HintText.Content);
            }
            finally
            {
                window.SetUiLanguage(previousLanguage, persist: false);
                window.Close();
            }
        });
    }

    [Fact]
    public void StudioClipboardTracksAudioAndClipPayloads()
    {
        StudioClipboard.SetAudio(new AudioSelectionData([0.1f, -0.1f], 2, 44100));
        Assert.Equal(StudioClipboardKind.AudioSelection, StudioClipboard.Kind);
        Assert.NotNull(StudioClipboard.Audio);

        using var doc = AudioDocument.FromSamples([0.2f, 0.2f], 2, 44100, "test.wav");
        var clip = new MultitrackClip(doc, 0);
        StudioClipboard.SetClips([new ClipBatchOperations.Entry(0, clip)]);
        Assert.Equal(StudioClipboardKind.ClipBatch, StudioClipboard.Kind);
        Assert.Single(StudioClipboard.Clips);

        StudioClipboard.ClearClipsMatching(doc);
        Assert.Empty(StudioClipboard.Clips);
        Assert.Equal(StudioClipboardKind.AudioSelection, StudioClipboard.Kind);
    }

    [Fact]
    public void AudioHardwareSettingsCanRepresentAsioWithoutHardware()
    {
        var asio = new AudioDeviceConfiguration
        {
            Backend = AudioBackendKind.Asio,
            DeviceId = "Test ASIO Driver",
            Channels = [0, 1],
            AsioBufferFrames = 256
        };
        asio.Validate(AudioDirection.Output);

        Assert.Equal(AudioBackendKind.Asio, asio.Backend);
        Assert.Equal([0, 1], asio.Channels);
        Assert.Equal(256, asio.AsioBufferFrames);
    }

    [Fact]
    public void ResxResourceManagerResolvesGermanAndEnglishStrings()
    {
        var previous = UiLocalization.CurrentLanguage;
        try
        {
            UiLocalization.CurrentLanguage = "de";
            Assert.Equal("Bereit", UiLocalization.GetResource("Status_Ready"));
            Assert.Equal("Abbrechen", UiLocalization.GetResource("Common_Cancel"));

            UiLocalization.CurrentLanguage = "en";
            Assert.Equal("Ready", UiLocalization.GetResource("Status_Ready"));
            Assert.Equal("Cancel", UiLocalization.GetResource("Common_Cancel"));
        }
        finally
        {
            UiLocalization.CurrentLanguage = previous;
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task DemoProjectBuilderCreatesValidSelfContainedProject()
    {
        var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wb_demo_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var projectPath = await DemoProjectBuilder.CreateOrLoadDemoProjectAsync(tempDir);
            Assert.True(System.IO.File.Exists(projectPath));
            var loaded = await ProjectStorage.LoadReferenceAsync(projectPath, System.Threading.CancellationToken.None);
            Assert.Equal(2, loaded.Project.Tracks.Count);
            Assert.All(loaded.Project.Tracks, t => Assert.NotEmpty(t.Clips));
        }
        finally
        {
            if (System.IO.Directory.Exists(tempDir))
                System.IO.Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void LeftSidebarWidthSurvivesSelectionChangesAndViewSwitches()
    {
        OnSta(() =>
        {
            var window = new MainWindow();
            try
            {
                var column = Assert.IsType<ColumnDefinition>(window.FindName("LeftPanesColumn"));
                window.ApplyCustomLeftPanesWidth(420, persist: false);
                Assert.Equal(420, column.Width.Value);

                // File list selection / refresh must not reset the user-resized width.
                window.RefreshSidebar();
                Assert.Equal(420, column.Width.Value);
                window.RefreshFileListForTest();
                Assert.Equal(420, column.Width.Value);

                // Switching between EditView and MultitrackView keeps the same width.
                var multitrackPanel = Assert.IsType<Border>(window.FindName("MultitrackPanel"));
                multitrackPanel.Visibility = Visibility.Visible;
                window.ApplyLeftPaneLayout();
                Assert.Equal(420, column.Width.Value);
                multitrackPanel.Visibility = Visibility.Collapsed;
                window.ApplyLeftPaneLayout();
                Assert.Equal(420, column.Width.Value);

                // Clamping stays within sane bounds.
                window.ApplyCustomLeftPanesWidth(5000, persist: false);
                Assert.Equal(900, column.Width.Value);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void EmptyStateOverlaysAndGettingStartedMenuAreLocalized()
    {
        OnSta(() =>
        {
            var window = new MainWindow();
            var previousLanguage = UiLocalization.CurrentLanguage;
            try
            {
                window.SetUiLanguage("en", persist: false);
                Assert.Equal(Visibility.Visible, Assert.IsType<Border>(window.FindName("EditEmptyOverlay")).Visibility);
                Assert.Equal("Open Audio File…", Assert.IsType<Button>(window.FindName("EditEmptyOpenButton")).Content);
                Assert.Equal("New Project…", Assert.IsType<Button>(window.FindName("MultitrackEmptyNewProjectButton")).Content);
                Assert.Null(window.FindName("MultitrackEmptyAddTrackButton"));
                Assert.Null(window.FindName("MultitrackEmptyImportButton"));

                var helpMenu = FindMenuItem(window.MainMenu, "_Help");
                Assert.NotNull(FindMenuItem(helpMenu, "Getting Started…"));

                window.SetUiLanguage("de", persist: false);
                Assert.Equal("Audiodatei öffnen…", Assert.IsType<Button>(window.FindName("EditEmptyOpenButton")).Content);
                Assert.Equal("Neues Projekt…", Assert.IsType<Button>(window.FindName("MultitrackEmptyNewProjectButton")).Content);
            }
            finally
            {
                window.SetUiLanguage(previousLanguage, persist: false);
                window.Close();
            }
        });
    }
}
