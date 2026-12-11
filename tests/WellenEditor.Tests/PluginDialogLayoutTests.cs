using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class PluginDialogLayoutTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PreviewControlsHaveOneLogicalParentAndAcceptFunctionalButtons(bool instrument, bool editingTrack)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var toolbar = new WrapPanel();
                var controls = VstPluginDialog.CreatePreviewControls(toolbar, instrument, editingTrack, Brushes.Black);
                var top = new StackPanel(); top.Children.Add(controls);
                var clicked = false; var preview = new Button { Content = "Vorhören" };
                preview.Click += (_, _) => clicked = true; toolbar.Children.Add(preview);
                preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(clicked);
                if (instrument)
                {
                    var expander = Assert.IsType<Expander>(controls);
                    Assert.Same(toolbar, expander.Content);
                    Assert.Equal(!editingTrack, expander.IsExpanded);
                    Assert.Same(expander, LogicalTreeHelper.GetParent(toolbar));
                }
                else
                {
                    Assert.Same(toolbar, controls);
                    Assert.Same(top, LogicalTreeHelper.GetParent(toolbar));
                }
            }
            catch (Exception exception) { error = exception; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
