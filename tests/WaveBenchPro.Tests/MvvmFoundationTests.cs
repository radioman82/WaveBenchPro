using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class MvvmFoundationTests
{
    private sealed class SampleObservable : ObservableObject
    {
        private string title = "initial";
        public string Title
        {
            get => title;
            set => SetProperty(ref title, value);
        }
    }

    [Fact]
    public void ObservableObject_RaisesPropertyChangedOnlyWhenValueChanges()
    {
        var vm = new SampleObservable();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Title = "initial";
        raised.Should().BeEmpty();

        vm.Title = "updated";
        raised.Should().Equal(nameof(SampleObservable.Title));
    }

    [Fact]
    public void RelayCommand_RespectsCanExecuteAndExecutes()
    {
        var allowed = false;
        var count = 0;
        var changed = 0;
        var cmd = new RelayCommand(() => count++, () => allowed);
        cmd.CanExecuteChanged += (_, _) => changed++;

        cmd.CanExecute(null).Should().BeFalse();
        cmd.Execute(null);
        count.Should().Be(0);

        allowed = true;
        cmd.RaiseCanExecuteChanged();
        changed.Should().Be(1);
        cmd.CanExecute(null).Should().BeTrue();
        cmd.Execute(null);
        count.Should().Be(1);
    }

    [Fact]
    public async Task ViewModelAsyncCommand_PreventsReentrantExecution()
    {
        var tcs = new TaskCompletionSource();
        var calls = 0;
        var cmd = new ViewModelAsyncCommand(async () =>
        {
            calls++;
            await tcs.Task;
        });

        var first = cmd.ExecuteAsync();
        cmd.IsExecuting.Should().BeTrue();
        cmd.CanExecute(null).Should().BeFalse();

        await cmd.ExecuteAsync();
        calls.Should().Be(1);

        tcs.SetResult();
        await first;
        cmd.IsExecuting.Should().BeFalse();
        cmd.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task ViewModelAsyncCommand_ForwardsExceptionsToErrorCallback()
    {
        Exception? captured = null;
        var cmd = new ViewModelAsyncCommand(
            () => throw new InvalidOperationException("boom"),
            onError: ex => captured = ex);

        await cmd.ExecuteAsync();

        captured.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be("boom");
        cmd.IsExecuting.Should().BeFalse();
    }

    [Fact]
    public void StatusReporter_UpdatesHintAndHardwareStatusWithNotifications()
    {
        var reporter = new StatusReporter();
        var changed = new List<string?>();
        reporter.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        reporter.ReportHint("Saved.");
        reporter.ReportHardwareStatus("WASAPI 48 kHz");

        reporter.HintText.Should().Be("Saved.");
        reporter.HardwareStatusText.Should().Be("WASAPI 48 kHz");
        changed.Should().Equal(nameof(IStatusReporter.HintText), nameof(IStatusReporter.HardwareStatusText));
    }
}
