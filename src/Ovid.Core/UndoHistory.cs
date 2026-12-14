namespace Ovid.Core;

/// <summary>A snapshot of the page and where the cursor was, used by undo and redo.</summary>
public sealed record EditorSnapshot(OvidDocument Document, int CursorOffset);

/// <summary>
/// Snapshot-based undo. Typing is grouped: a burst of the same kind of edit with no pause longer than
/// <see cref="GroupWindow"/> undoes as one step, so Ctrl+Z removes a phrase rather than a letter.
/// </summary>
public sealed class UndoHistory<T>
{
    public enum EditKind { Insert, Delete, Format, Replace }

    private readonly List<T> _undo = new();
    private readonly Stack<T> _redo = new();
    private EditKind? _lastKind;
    private DateTime _lastEdit = DateTime.MinValue;

    public int Capacity { get; }
    public TimeSpan GroupWindow { get; }

    public UndoHistory(int capacity = 300, TimeSpan? groupWindow = null)
    {
        Capacity = capacity;
        GroupWindow = groupWindow ?? TimeSpan.FromSeconds(1.5);
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// Call just before an edit. Returns true when the edit starts a new undo step, in which case
    /// <paramref name="captureBefore"/> is called to record the state before it.
    /// </summary>
    public bool BeforeEdit(EditKind kind, DateTime now, Func<T> captureBefore)
    {
        bool newGroup = kind is EditKind.Format or EditKind.Replace
                        || _lastKind != kind
                        || now - _lastEdit > GroupWindow;
        _lastKind = kind is EditKind.Format or EditKind.Replace ? null : kind;
        _lastEdit = now;
        _redo.Clear();
        if (!newGroup) return false;
        _undo.Add(captureBefore());
        if (_undo.Count > Capacity) _undo.RemoveAt(0);
        return true;
    }

    /// <summary>Ends the current typing group, e.g. when the cursor is moved by hand.</summary>
    public void Break() => _lastKind = null;

    public bool TryUndo(T current, out T previous)
    {
        Break();
        if (_undo.Count == 0) { previous = default!; return false; }
        previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Push(current);
        return true;
    }

    public bool TryRedo(T current, out T next)
    {
        Break();
        if (_redo.Count == 0) { next = default!; return false; }
        next = _redo.Pop();
        _undo.Add(current);
        return true;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        Break();
    }
}
