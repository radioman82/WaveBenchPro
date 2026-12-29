using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Spurköpfe links, gemeinsame Zeitleiste rechts. Clips referenzieren Audiodokumente.</summary>
public sealed partial class SequencerView
{
    private sealed partial class SequencerTimeline
    {
        private void AttachContextMenu()
        {
            ContextMenu = new ContextMenu();
            ContextMenuOpening += (_, e) =>
            {
                if (owner.project is not { } project) return;
                var p = Mouse.GetPosition(this);
                var row = owner.RowAt(p.Y);
                MultitrackClip? clickedClip = null;
                if (p.Y >= 28 && row >= 0 && row < project.Tracks.Count)
                {
                    var track = project.Tracks[row];
                    clickedClip = track.Clips.LastOrDefault(c => p.X >= X(c.StartFrame) && p.X <= X(c.StartFrame) + c.SourceDuration.TotalSeconds * c.DurationScale * PixelsPerSecond);
                    owner.SelectTrack(track, clickedClip, activateLive: true, preserveClipSelection: clickedClip is not null && owner.IsClipSelected(clickedClip));
                }
                var clickedBeat = Math.Max(0, Math.Round(owner.scale.XToBeat(p.X)));

                // Keep the visible edit cursor fixed while choosing a split command.
                if (clickedClip is not null) owner.ClipEditStarting?.Invoke();

                var menu = ContextMenu!;
                menu.Items.Clear();
                var insertion = owner.TimelineInsertionTarget(p);
                foreach (var command in owner.CreateInsertionCommands(row < project.Tracks.Count ? project.Tracks[row] : null, insertion.Frame)) menu.Items.Add(command);
                menu.Items.Add(new Separator());
                if (p.Y >= 28 && row >= 0 && row < project.Tracks.Count)
                {
                    menu.Items.Add(owner.CreateSplitCommand(project.Tracks[row], clickedClip));
                    menu.Items.Add(owner.CreateEditCommand(project.Tracks[row], clickedClip));
                }
                if (row >= 0 && row < project.Tracks.Count && owner.GetPlaybackRange() is not null)
                {
                    var selectionTrack = project.Tracks[row];
                    var removeRange = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_RemoveRangeKeepGap") };
                    removeRange.Click += (_, _) => { owner.HasEditRangeSelection = true; owner.SelectionDeleteRequested?.Invoke(selectionTrack); };
                    menu.Items.Add(removeRange);
                }
                if (clickedClip != null)
                {
                    var editTrack = project.Tracks[row];
                    var editClip = clickedClip;
                    void Changed() { owner.ClipEditStarting?.Invoke(); owner.SetProject(project); owner.ProjectChanged?.Invoke(); }
                    var rename = new MenuItem { Header = UiLocalization.GetResource("Ui_Rename") };
                    rename.Click += (_, _) =>
                    {
                        var name = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_RenameClipTitle"), UiLocalization.GetResource("Sequencer_Dialog_RenameClipLabel"), editClip.DisplayName);
                        if (string.IsNullOrWhiteSpace(name) || name.Length > 256) return;
                        editClip.Name = name.Trim(); Changed();
                    };
                    menu.Items.Add(rename);
                    var colors = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_ColorMenu") };
                    foreach (var color in new[]
                    {
                        (UiLocalization.GetResource("Sequencer_Clip_ColorDefault"), (string?)null),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorTeal"), "#4CBFB0"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorBlue"), "#6799D7"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorYellow"), "#CFAE61"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorViolet"), "#AB84C2"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorRed"), "#DB7777")
                    })
                    {
                        var colorItem = new MenuItem { Header = color.Item1, IsCheckable = true, IsChecked = editClip.ColorHex == color.Item2 };
                        colorItem.Click += (_, _) => { editClip.ColorHex = color.Item2; Changed(); };
                        colors.Items.Add(colorItem);
                    }
                    menu.Items.Add(colors);
                    var copyItem = new MenuItem { Header = UiLocalization.GetResource("Ui_Copy") };
                    copyItem.Click += (_, _) => owner.CopySelectedClip();
                    menu.Items.Add(copyItem);
                    var cutItem = new MenuItem { Header = UiLocalization.GetResource("Ui_Cut") };
                    cutItem.Click += (_, _) => owner.CopySelectedClip(cut: true);
                    menu.Items.Add(cutItem);
                    var deleteItem = new MenuItem { Header = UiLocalization.GetResource(owner.SelectedClips.Count > 1 ? "Sequencer_Clip_RemoveMultipleKeepOriginals" : "Sequencer_Clip_RemoveSingleKeepOriginal") };
                    deleteItem.Click += (_, _) => { if (owner.DeleteSelectedClip()) Changed(); };
                    menu.Items.Add(deleteItem);
                    var trim = new MenuItem
                    {
                        Header = UiLocalization.GetResource("Sequencer_Clip_TrimEdges"),
                        ToolTip = UiLocalization.GetResource("Sequencer_Clip_TrimEdgesToolTip")
                    };
                    trim.Click += (_, _) =>
                    {
                        var input = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesTitle"), UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesLabel"),
                            $"{editClip.SourceOffsetFrames};{editClip.SourceOffsetFrames + editClip.SourceFrameCount}");
                        if (input is null) return;
                        var values = input.Split(';');
                        if (values.Length != 2 || !long.TryParse(values[0].Trim(), out var from) || !long.TryParse(values[1].Trim(), out var to))
                        { MessageBox.Show(Window.GetWindow(owner), UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesInvalid")); return; }
                        try { ClipOperations.Execute(project, new("trim", editTrack.Id, editClip.Id, SourceOffset: from, SourceLength: checked(to - from))); Changed(); }
                        catch (Exception error) { MessageBox.Show(Window.GetWindow(owner), error.Message, UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesTitle")); }
                    };
                    menu.Items.Add(trim);
                    var crossfade = new MenuItem
                    {
                        Header = UiLocalization.GetResource("Sequencer_Clip_CrossfadeNext"),
                        IsEnabled = editTrack.Clips.Any(c => c.StartFrame > editClip.StartFrame),
                        ToolTip = UiLocalization.GetResource("Sequencer_Clip_CrossfadeNextTip")
                    };
                    crossfade.Click += (_, _) =>
                    {
                        var input = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_CrossfadeTitle"), UiLocalization.GetResource("Sequencer_Dialog_CrossfadeLabel"), "100");
                        if (input is null) return;
                        if (!double.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)) return;
                        try { ClipOperations.Execute(project, new("crossfade", editTrack.Id, editClip.Id, FadeOutMs: ms)); Changed(); }
                        catch (Exception error) { MessageBox.Show(Window.GetWindow(owner), error.Message, UiLocalization.GetResource("Sequencer_Dialog_CrossfadeTitle")); }
                    };
                    menu.Items.Add(crossfade);
                    var tempoItem = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_MatchTempo"), IsEnabled = !editTrack.IsInstrumentTrack };
                    tempoItem.Click += (_, _) =>
                    {
                        var input = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_MatchTempoTitle"), UiLocalization.GetResource("Sequencer_Dialog_MatchTempoLabel"), "120");
                        if (input is null) return;
                        if (!double.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var sourceBpm) || !double.IsFinite(sourceBpm) || sourceBpm is < 30 or > 300)
                        { MessageBox.Show(Window.GetWindow(owner), UiLocalization.GetResource("Sequencer_Dialog_MatchTempoInvalid")); return; }
                        project.AdaptClipTempo(editTrack, editClip, sourceBpm, project.Bpm); Changed();
                    };
                    menu.Items.Add(tempoItem);
                    var followTempo = new MenuItem
                    {
                        Header = UiLocalization.GetResource("Sequencer_Clip_FollowProjectTempo"),
                        IsCheckable = true,
                        IsChecked = editClip.FollowProjectTempo,
                        IsEnabled = editClip.SourceBpm.HasValue && !editTrack.IsInstrumentTrack,
                        ToolTip = UiLocalization.GetResource("Sequencer_Clip_MatchTempoTip")
                    };
                    followTempo.Click += (_, _) =>
                    {
                        editClip.FollowProjectTempo = followTempo.IsChecked;
                        if (editClip.FollowProjectTempo && editClip.SourceBpm is { } sourceTempo) project.AdaptClipTempo(editTrack, editClip, sourceTempo, project.Bpm);
                        Changed();
                    };
                    menu.Items.Add(followTempo);
                    var originalTempo = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_RestoreOriginalTempo"), IsEnabled = editClip.DurationScale != 1 };
                    originalTempo.Click += (_, _) => { editClip.DurationScale = 1; editClip.FollowProjectTempo = false; editClip.SourceBpm = null; editClip.TargetBpm = null; Changed(); };
                    menu.Items.Add(originalTempo);
                    menu.Items.Add(new Separator());
                    if (row >= 0 && row < project.Tracks.Count && project.Tracks[row].IsInstrumentTrack)
                    {
                        var targetTrack = project.Tracks[row];
                        var itemVst = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_EditVstInstrument") };
                        itemVst.Click += (_, _) => owner.InstrumentRequested?.Invoke(targetTrack);
                        menu.Items.Add(itemVst);
                    }

                    var clipStartBeat = clickedClip.StartFrame / (double)project.FramesPerBeat;
                    var durFrames = clickedClip.SourceFrameCount * clickedClip.DurationScale * project.SampleRate / clickedClip.Source.SampleRate;
                    var clipEndBeat = clipStartBeat + durFrames / project.FramesPerBeat;

                    var itemClipLoop = new MenuItem { Header = UiLocalization.Format("Sequencer_Clip_SetLoopToClip", clickedClip.Source.DisplayName) };
                    itemClipLoop.Click += (_, _) => owner.SetPlaybackRangeBeats(Math.Round(clipStartBeat), Math.Round(clipEndBeat));
                    menu.Items.Add(itemClipLoop);

                    var targetTrackForDup = project.Tracks[row];
                    var clipForDup = clickedClip;
                    var itemDup1 = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_DuplicateOne") };
                    itemDup1.Click += (_, _) =>
                    {
                        owner.ClipEditStarting?.Invoke();
                        DuplicateClip(targetTrackForDup, clipForDup, 1, project.SampleRate);
                        owner.SetProject(project);
                        owner.ProjectChanged?.Invoke();
                    };
                    menu.Items.Add(itemDup1);

                    var itemDup4 = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_Repeat4x") };
                    itemDup4.Click += (_, _) =>
                    {
                        owner.ClipEditStarting?.Invoke();
                        DuplicateClip(targetTrackForDup, clipForDup, 3, project.SampleRate);
                        owner.SetProject(project);
                        owner.ProjectChanged?.Invoke();
                    };
                    menu.Items.Add(itemDup4);
                    var repeatPattern = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_RepeatPattern4x") };
                    repeatPattern.Click += (_, _) => owner.RepeatSelectedPattern(3);
                    menu.Items.Add(repeatPattern);

                    var itemClipGain = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_VolumeAndFades") };
                    itemClipGain.Click += (_, _) =>
                    {
                        if (EditClipGainAndFades(clipForDup))
                        {
                            owner.SetProject(project);
                            owner.ProjectChanged?.Invoke();
                        }
                    };
                    menu.Items.Add(itemClipGain);
                    menu.Items.Add(new Separator());
                }

                var barStart = Math.Floor(clickedBeat / 4) * 4;
                var barNumber = (int)(barStart / 4) + 1;

                var item2Bars = new MenuItem { Header = UiLocalization.Format("SequencerView_Loop2BarsFrom", barNumber) };
                item2Bars.Click += (_, _) => owner.SetPlaybackRangeBeats(barStart, barStart + 8);
                menu.Items.Add(item2Bars);

                var item4Bars = new MenuItem { Header = UiLocalization.Format("SequencerView_Loop4BarsFrom", barNumber) };
                item4Bars.Click += (_, _) => owner.SetPlaybackRangeBeats(barStart, barStart + 16);
                menu.Items.Add(item4Bars);

                var item8Bars = new MenuItem { Header = UiLocalization.Format("SequencerView_Loop8BarsFrom", barNumber) };
                item8Bars.Click += (_, _) => owner.SetPlaybackRangeBeats(barStart, barStart + 32);
                menu.Items.Add(item8Bars);

                menu.Items.Add(new Separator());

                var itemAll = new MenuItem { Header = UiLocalization.GetResource("SequencerView_SetLoopEntireProject") };
                itemAll.Click += (_, _) =>
                {
                    var totalFrames = project.TimelineFrames;
                    var endBeat = totalFrames / (double)project.FramesPerBeat;
                    owner.SetPlaybackRangeBeats(0, Math.Max(4, Math.Ceiling(endBeat)));
                };
                menu.Items.Add(itemAll);

                if (owner.rangeAnchor != null)
                {
                    var itemClear = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_ClearLoopRange") };
                    itemClear.Click += (_, _) => owner.ClearPlaybackRange();
                    menu.Items.Add(itemClear);
                }

                menu.PlacementTarget = this;
                owner.StyleContextMenu(menu);
            };
        }

        private string? PromptClipValue(string title, string label, string initial)
        {
            var win = new Window { Title = title, Owner = Window.GetWindow(owner), Width = 370, Height = 180, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
            var panel = new StackPanel { Margin = new Thickness(15) };
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8) });
            var input = new TextBox { Text = initial, MaxLength = 256 };
            panel.Children.Add(input);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var ok = new Button { Content = UiLocalization.GetResource("SampleFactory_Apply"), IsDefault = true, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 8, 0) };
            ok.Click += (_, _) => win.DialogResult = true;
            buttons.Children.Add(ok); buttons.Children.Add(new Button { Content = UiLocalization.GetResource("Common_Cancel"), IsCancel = true, Padding = new Thickness(8, 3, 8, 3) });
            panel.Children.Add(buttons); win.Content = panel;
            return win.ShowDialog() == true ? input.Text : null;
        }

        private bool EditClipGainAndFades(MultitrackClip clip)
        {
            var win = new Window
            {
                Title = $"Clip: {clip.Source.DisplayName}",
                Width = 320,
                Height = 215,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Window.GetWindow(owner),
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(22, 29, 34))),
                Foreground = Brushes.White
            };
            var grid = new Grid { Margin = new Thickness(12) };
            for (var i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            TextBox AddRow(int r, string label, string initial)
            {
                var tb = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
                var box = new TextBox { Text = initial, Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(tb, r); Grid.SetColumn(tb, 0);
                Grid.SetRow(box, r); Grid.SetColumn(box, 1);
                grid.Children.Add(tb); grid.Children.Add(box);
                return box;
            }

            var gainBox = AddRow(0, "Lautstärke (dB):", clip.GainDb.ToString("0.0", CultureInfo.InvariantCulture));
            var fiBox = AddRow(1, "Fade-In (ms):", clip.FadeInMs.ToString("0", CultureInfo.InvariantCulture));
            var foBox = AddRow(2, "Fade-Out (ms):", clip.FadeOutMs.ToString("0", CultureInfo.InvariantCulture));

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var ok = new Button { Content = "OK", Width = 75, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel"), Width = 85, IsCancel = true };
            ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
            btns.Children.Add(ok); btns.Children.Add(cancel);
            Grid.SetRow(btns, 3); Grid.SetColumnSpan(btns, 2);
            grid.Children.Add(btns);
            win.Content = grid;
            if (win.ShowDialog() != true) return false;

            if (double.TryParse(gainBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var g)) clip.GainDb = g;
            if (double.TryParse(fiBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var fi)) clip.FadeInMs = fi;
            if (double.TryParse(foBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var fo)) clip.FadeOutMs = fo;
            return true;
        }
    }
}
