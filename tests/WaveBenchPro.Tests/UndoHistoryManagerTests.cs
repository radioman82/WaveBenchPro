using System;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class UndoHistoryManagerTests
{
    private sealed class TestUndoCommand : IUndoableCommand
    {
        public string Description { get; }
        public int ExecuteCount { get; private set; }
        public int UndoCount { get; private set; }
        public bool Disposed { get; private set; }
        public bool ThrowOnUndo { get; set; }

        public TestUndoCommand(string description) => Description = description;

        public void Execute() => ExecuteCount++;

        public void Undo()
        {
            if (ThrowOnUndo) throw new InvalidOperationException("undo failed");
            UndoCount++;
        }

        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void RecordUndoRedo_MaintainsSingleStackInvariants_AndDisposesClearedRedo()
    {
        using var manager = new UndoHistoryManager();
        var cmd1 = new TestUndoCommand("Step 1");
        var cmd2 = new TestUndoCommand("Step 2");
        var cmd3 = new TestUndoCommand("Step 3");

        manager.Record(cmd1);
        manager.Record(cmd2);
        manager.CanUndo.Should().BeTrue();
        manager.LastUndoDescription.Should().Be("Step 2");

        manager.Undo().Should().BeTrue();
        cmd2.UndoCount.Should().Be(1);
        manager.CanRedo.Should().BeTrue();
        manager.LastRedoDescription.Should().Be("Step 2");
        manager.LastUndoDescription.Should().Be("Step 1");

        // Recording a new command clears and disposes redo commands.
        manager.Record(cmd3);
        cmd2.Disposed.Should().BeTrue();
        manager.CanRedo.Should().BeFalse();
        manager.LastUndoDescription.Should().Be("Step 3");

        manager.Undo().Should().BeTrue();
        manager.Redo().Should().BeTrue();
        cmd3.ExecuteCount.Should().Be(1);
    }

    [Fact]
    public void UndoFailure_RestoresCommandToUndoStack()
    {
        using var manager = new UndoHistoryManager();
        var cmd = new TestUndoCommand("Failing") { ThrowOnUndo = true };
        manager.Record(cmd);

        Action act = () => manager.Undo();
        act.Should().Throw<InvalidOperationException>();
        manager.CanUndo.Should().BeTrue();
        manager.CanRedo.Should().BeFalse();
    }
}
