using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Text;

namespace fullscreen.Editing;

/// <summary>One history for native editor input, programmatic edits and modal editing.</summary>
internal sealed class EditorUndoHistory {
    private const int MaxEntries = 200;
    private const int MaxCharacters = 4 * 1024 * 1024;
    private readonly CodeEditor _editor;
    private readonly ITextDocument _document;
    private readonly List<Entry> _entries = [];
    private ITextSnapshot _snapshot;
    private int _next, _characters;
    private bool _replaying, _grouping;
    private Entry? _group;
    private int _groupCaret;

    private readonly record struct Change(int Position, string Removed, string Inserted);
    private sealed class Entry(int caret, Change? change = null) {
        public readonly List<Change> Changes = change is { } edit ? [edit] : [];
        public readonly int BeforeCaret = caret;
        public int AfterCaret = change is { } edit ? edit.Position + edit.Inserted.Length : caret;
        public int Characters = change is { } edit ? edit.Removed.Length + edit.Inserted.Length : 0;
        public bool Typing;
        public Action<bool>? RestoreSetting;
        public long ChangedAt = Environment.TickCount64;
    }

    public EditorUndoHistory(CodeEditor editor) {
        _editor = editor;
        _document = editor.TextDocument;
        _editor.EnableUndo = false;
        _snapshot = editor.TextDocument.CurrentSnapshot;
        editor.TextDocument.Changed += OnChanged;
    }

    public bool CanUndo => _next > 0;
    public bool CanRedo => _next < _entries.Count;
    public bool InGroup => _grouping;

    public void CompleteTyping() {
        if (_grouping || _next == 0) return;
        var current = _entries[_next - 1];
        if (current.Changes.Count != 1 || current.Changes[0].Removed.Length != 0) return;
        current.Typing = true;
        if (_next < 2) return;
        var previous = _entries[_next - 2];
        var change = current.Changes[0];
        if (!previous.Typing || previous.AfterCaret != change.Position || current.ChangedAt - previous.ChangedAt > 500 || change.Inserted.Contains('\n')) return;
        previous.Changes.Add(change);
        previous.Characters += current.Characters;
        previous.AfterCaret = current.AfterCaret;
        previous.ChangedAt = current.ChangedAt;
        _entries.RemoveAt(--_next);
    }

    public void BreakTyping() {
        if (_next > 0) _entries[_next - 1].Typing = false;
    }

    public void BeginGroup() {
        BreakTyping();
        _grouping = true;
        _group = null;
        _groupCaret = _editor.CaretIndex;
    }

    public void EndGroup() {
        if (_group is not null) _group.AfterCaret = _editor.CaretIndex;
        _group = null;
        _grouping = false;
    }

    private void OnChanged(object? sender, TextDocumentChangedEventArgs e) {
        var before = _snapshot;
        _snapshot = _editor.TextDocument.CurrentSnapshot;
        if (_replaying) return;
        string removed = Read(before, e.Position, e.RemovedLength);
        string inserted = e.InsertedTextHint ?? Read(_snapshot, e.Position, e.InsertedLength);
        if (removed == inserted) return;
        var change = new Change(e.Position, removed, inserted);
        DiscardRedo();

        var entry = _group;
        int size = removed.Length + inserted.Length;
        if (entry is null) {
            entry = new Entry(_grouping ? _groupCaret : Math.Min(_editor.CaretIndex, before.Length), change);
            _entries.Add(entry);
            _next++;
            if (_grouping) _group = entry;
        }
        else {
            entry.Changes.Add(change);
            entry.Characters += size;
            entry.AfterCaret = e.Position + inserted.Length;
            entry.ChangedAt = Environment.TickCount64;
        }
        _characters += size;
        TrimHistory();
    }

    public void RecordSetting(Action<bool> restore) {
        DiscardRedo();
        if (_group is null) {
            _group = new Entry(_groupCaret);
            _entries.Add(_group);
            _next++;
        }
        _group.RestoreSetting = restore;
        TrimHistory();
    }

    private void DiscardRedo() {
        while (_entries.Count > _next) {
            _characters -= _entries[^1].Characters;
            _entries.RemoveAt(_entries.Count - 1);
        }
    }

    private void TrimHistory() {
        while (_entries.Count > 1 && (_entries.Count > MaxEntries || _characters > MaxCharacters)) {
            _characters -= _entries[0].Characters;
            _entries.RemoveAt(0);
            _next--;
        }
    }

    public void Undo() {
        EndGroup();
        BreakTyping();
        if (CanUndo) Replay(_entries[--_next], undo: true);
    }

    public void Redo() {
        EndGroup();
        BreakTyping();
        if (CanRedo) Replay(_entries[_next++], undo: false);
    }

    private void Replay(Entry entry, bool undo) {
        _replaying = true;
        try {
            using var update = _document.BeginUpdate();
            for (int i = 0; i < entry.Changes.Count; i++) {
                var change = entry.Changes[undo ? entry.Changes.Count - i - 1 : i];
                _document.Replace(change.Position, undo ? change.Inserted.Length : change.Removed.Length,
                    undo ? change.Removed : change.Inserted);
            }
            entry.RestoreSetting?.Invoke(undo);
            _editor.GoToPosition(Math.Clamp(undo ? entry.BeforeCaret : entry.AfterCaret, 0, _snapshot.Length));
        }
        finally { _replaying = false; }
    }

    private static string Read(ITextSnapshot snapshot, int position, int length) => length == 0 ? "" :
        string.Create(length, (snapshot, position), static (span, state) => state.snapshot.CopyTo(state.position, span));
}
