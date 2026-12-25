using System.Text;
using fullscreen.Files;

namespace fullscreen.Editing;

/// <summary>File identity and last saved snapshot; UI text is kept separately by the editor.</summary>
public sealed class EditorDocument {
    public string? Path { get; }
    public string Text { get; }
    public string? RecoveryPath { get; private set; }
    internal string? LinkTarget => _snapshot?.LinkTarget;
    internal byte[] SavedBytes => _snapshot!.Original;
    private readonly FileEditSnapshot? _snapshot;
    private RemoteEditorStore? _remoteStore;
    private RemoteEditorStore.Snapshot? _remoteSnapshot;
    private bool _interactiveRemote;
    internal string EncodingName => _snapshot?.EncodingName ?? "UTF-8";
    internal string LineEndingName { get; }
    internal static string[] EncodingNames => ["UTF-8", "UTF-8 BOM", "UTF-16 LE", "UTF-16 BE"];
    private static Encoding GetEncoding(string name) => name switch {
        "UTF-8 BOM" => new UTF8Encoding(true, true),
        "UTF-16 LE" => new UnicodeEncoding(false, true, true),
        "UTF-16 BE" => new UnicodeEncoding(true, true, true),
        _ => new UTF8Encoding(false, true)
    };
    public EditorDocument(string text, string? path = null, FileEditSnapshot? snapshot = null) {
        Text = text; Path = path; _snapshot = snapshot;
        LineEndingName = text.Contains("\r\n", StringComparison.Ordinal) ? "CRLF" : "LF";
    }
    public static async Task<EditorDocument> OpenAsync(string path, CancellationToken token) {
        path = System.IO.Path.GetFullPath(path);
        if (!Directory.Exists(System.IO.Path.GetDirectoryName(path))) throw new DirectoryNotFoundException("The parent directory must exist.");
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) when (new FileInfo(path).LinkTarget is null) { return new("", path); }
        if ((attributes & FileAttributes.Directory) != 0) throw new IOException("Choose a file rather than a directory.");
        var snapshot = await FileEditSnapshot.LoadAsync(path, token).ConfigureAwait(false);
        return new(snapshot.Text, path, snapshot);
    }
    internal static async Task<EditorDocument> OpenRemoteAsync(RemoteEditorStore store, string path, CancellationToken token) {
        var snapshot = await store.OpenAsync(path, token).ConfigureAwait(false);
        return FromRemoteSnapshot(store, snapshot);
    }
    internal static EditorDocument FromRemoteSnapshot(RemoteEditorStore store, RemoteEditorStore.Snapshot snapshot) {
        return new(snapshot.Text.Text, snapshot.Path, snapshot.Text) {
            _remoteStore = store,
            _remoteSnapshot = snapshot
        };
    }
    internal static EditorDocument NewRemote(RemoteEditorStore store) => new("") { _remoteStore = store };
    internal static EditorDocument InteractiveRemote(RemoteEditorStore store, FileEditSnapshot snapshot) =>
        new(snapshot.Text, snapshot.Path, snapshot) { _interactiveRemote = true, _remoteStore = store };
    public Task<EditorDocument> SaveAsync(string text, string path, CancellationToken token) => SaveAsync(text, path, null, null, token);
    internal async Task<EditorDocument> SaveAsync(string text, string path, string? encodingName, string? lineEnding, CancellationToken token) {
        if (_interactiveRemote) {
            token.ThrowIfCancellationRequested();
            if (path != Path) throw new IOException("Use fedit -Session with a workspace to save to another remote file.");
            var bytes = _snapshot!.Encode(text, encodingName is null ? null : GetEncoding(encodingName), lineEnding);
            return InteractiveRemote(_remoteStore!, FileEditSnapshot.FromBytes(path, bytes, _snapshot.LinkTarget));
        }
        if (_remoteStore is not null) {
            var target = _remoteSnapshot;
            if (target is null || !string.Equals(path, Path, StringComparison.Ordinal)) {
                target = await _remoteStore.OpenAsync(path, token).ConfigureAwait(false);
                if (target.Exists) throw new IOException("Save as cannot overwrite an existing file.");
            }
            Encoding? remoteEncoding = encodingName is null ? null : GetEncoding(encodingName);
            byte[] content = (_remoteSnapshot?.Text ?? FileEditSnapshot.FromBytes(path, [])).Encode(text, remoteEncoding, lineEnding);
            var remoteSaved = await _remoteStore.SaveAsync(target, content, token).ConfigureAwait(false);
            return new(remoteSaved.Snapshot.Text.Text, remoteSaved.Snapshot.Path, remoteSaved.Snapshot.Text) {
                _remoteStore = _remoteStore,
                _remoteSnapshot = remoteSaved.Snapshot,
                RecoveryPath = remoteSaved.RecoveryPath
            };
        }
        path = System.IO.Path.GetFullPath(path);
        Encoding? encoding = encodingName is null ? null : GetEncoding(encodingName);
        if (_snapshot is not null && FileManagerModel.PathComparer.Equals(path, Path)) await _snapshot.SaveAsync(text, encoding, lineEnding, token).ConfigureAwait(false);
        else {
            if (lineEnding is not null) text = text.ReplaceLineEndings(lineEnding);
            encoding ??= GetEncoding(EncodingName);
            if (encoding.GetByteCount(text) + encoding.GetPreamble().Length > 1024 * 1024) throw new IOException("Editor files are limited to 1 MiB.");
            if (Encoding.UTF8.GetByteCount(text) > 1024 * 1024) throw new IOException("Editor files are limited to 1 MiB.");
            if (System.IO.Path.GetFileName(path).Length == 0 || !Directory.Exists(System.IO.Path.GetDirectoryName(path))) throw new DirectoryNotFoundException("Choose a file in an existing directory.");
            string temporary = path + ".fullscreen-new-" + Guid.NewGuid().ToString("N");
            try {
                await File.WriteAllTextAsync(temporary, text, encoding, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested(); File.Move(temporary, path, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        var saved = await OpenAsync(path, token).ConfigureAwait(false);
        saved.RecoveryPath = FileManagerModel.PathComparer.Equals(path, Path) ? _snapshot?.RecoveryPath : null;
        return saved;
    }
}
