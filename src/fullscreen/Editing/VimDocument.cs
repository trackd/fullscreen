using XenoAtom.Terminal.UI.Text;

namespace fullscreen.Editing;

// Text input is a bubbling event in XenoAtom. In Normal mode the native editor
// must leave the document untouched until the Vim binding interprets that input.
internal sealed class VimDocument(ITextDocument inner, Func<bool> normalMode) : ITextDocument {
    internal ITextDocument Inner => inner;
    internal int? BlockedPosition { get; set; }
    public ITextSnapshot CurrentSnapshot => inner.CurrentSnapshot;
    public int Version => inner.Version;
    public event EventHandler<TextDocumentChangedEventArgs> Changed {
        add => inner.Changed += value;
        remove => inner.Changed -= value;
    }
    public IDisposable BeginUpdate() => inner.BeginUpdate();
    public void Insert(int position, ReadOnlySpan<char> text) => Replace(position, 0, text);
    public void Remove(int position, int length) => Replace(position, length, []);
    public void Replace(int position, int length, ReadOnlySpan<char> text) {
        if (normalMode()) BlockedPosition ??= position;
        else inner.Replace(position, length, text);
    }
}
