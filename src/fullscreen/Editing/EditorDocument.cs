using System.Text;
using fullscreen.Files;

namespace fullscreen.Editing;

/// <summary>File identity and last saved snapshot; UI text is kept separately by the editor.</summary>
public sealed class EditorDocument {
    public string? Path { get; }
    public string Text { get; }
    public string? RecoveryPath { get; private set; }
    private readonly FileEditSnapshot? _snapshot;
    public EditorDocument(string text, string? path = null, FileEditSnapshot? snapshot = null) { Text = text; Path = path; _snapshot = snapshot; }
    public static async Task<EditorDocument> OpenAsync(string path, CancellationToken token) {
        path = System.IO.Path.GetFullPath(path);
        if (!Directory.Exists(System.IO.Path.GetDirectoryName(path))) throw new DirectoryNotFoundException("The parent directory must exist.");
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return new("", path); }
        if ((attributes & FileAttributes.Directory) != 0) throw new IOException("Choose a file rather than a directory.");
        var snapshot = await FileEditSnapshot.LoadAsync(path, token).ConfigureAwait(false);
        return new(snapshot.Text, path, snapshot);
    }
    public async Task<EditorDocument> SaveAsync(string text, string path, CancellationToken token) {
        path = System.IO.Path.GetFullPath(path);
        if (_snapshot is not null && FileManagerModel.PathComparer.Equals(path, Path)) await _snapshot.SaveAsync(text, token).ConfigureAwait(false);
        else {
            if (Encoding.UTF8.GetByteCount(text) > 1024 * 1024) throw new IOException("Editor files are limited to 1 MiB.");
            if (System.IO.Path.GetFileName(path).Length == 0 || !Directory.Exists(System.IO.Path.GetDirectoryName(path))) throw new DirectoryNotFoundException("Choose a file in an existing directory.");
            string temporary = path + ".fullscreen-new-" + Guid.NewGuid().ToString("N");
            try {
                await File.WriteAllTextAsync(temporary, text, new UTF8Encoding(false), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested(); File.Move(temporary, path, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        var saved = await OpenAsync(path, token).ConfigureAwait(false);
        saved.RecoveryPath = FileManagerModel.PathComparer.Equals(path, Path) ? _snapshot?.RecoveryPath : null;
        return saved;
    }
}
