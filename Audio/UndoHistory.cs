using System;
using System.Collections.Generic;
using System.Linq;

namespace WaveBenchPro;

/// <summary>
/// Represents a single reversible edit step in an <see cref="AudioDocument"/>.
/// </summary>
internal interface IUndoableCommand : IDisposable
{
    string Description { get; }
    void Execute();
    void Undo();
}

/// <summary>
/// Manages unified undo and redo command stacks so descriptions, audio mementos,
/// and applied effect states can never drift out of sync.
/// </summary>
internal sealed class UndoHistoryManager : IDisposable
{
    private readonly Stack<IUndoableCommand> undoStack = new();
    private readonly Stack<IUndoableCommand> redoStack = new();

    public bool CanUndo => undoStack.Count > 0;
    public bool CanRedo => redoStack.Count > 0;
    public int UndoCount => undoStack.Count;
    public int RedoCount => redoStack.Count;
    public string? LastUndoDescription => undoStack.TryPeek(out var cmd) ? cmd.Description : null;
    public string? LastRedoDescription => redoStack.TryPeek(out var cmd) ? cmd.Description : null;

    public void Record(IUndoableCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        undoStack.Push(command);
        ClearStack(redoStack);
    }

    public bool Undo()
    {
        if (!undoStack.TryPop(out var command)) return false;
        try
        {
            command.Undo();
            redoStack.Push(command);
            return true;
        }
        catch
        {
            undoStack.Push(command);
            throw;
        }
    }

    public bool Redo()
    {
        if (!redoStack.TryPop(out var command)) return false;
        try
        {
            command.Execute();
            undoStack.Push(command);
            return true;
        }
        catch
        {
            redoStack.Push(command);
            throw;
        }
    }

    public void TransformAll(Func<IUndoableCommand, IUndoableCommand> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        TransformStack(undoStack, transform);
        TransformStack(redoStack, transform);
    }

    public void Clear()
    {
        ClearStack(undoStack);
        ClearStack(redoStack);
    }

    public void Dispose() => Clear();

    private static void TransformStack(Stack<IUndoableCommand> stack, Func<IUndoableCommand, IUndoableCommand> transform)
    {
        if (stack.Count == 0) return;
        var items = stack.Reverse().ToArray();
        var converted = new List<IUndoableCommand>(items.Length);
        try
        {
            foreach (var item in items)
                converted.Add(transform(item));
        }
        catch
        {
            foreach (var item in converted)
                if (!items.Contains(item)) item.Dispose();
            throw;
        }

        stack.Clear();
        foreach (var item in converted)
            stack.Push(item);
    }

    private static void ClearStack(Stack<IUndoableCommand> stack)
    {
        while (stack.TryPop(out var command))
            command.Dispose();
    }
}