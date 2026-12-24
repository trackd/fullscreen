using System.Text;

namespace fullscreen.Files;

/// <summary>Bounded UTF text editing with encoding preservation and stale-content checks.</summary>
public sealed class FileEditSnapshot {
    private readonly byte[] _original;
    private readonly Encoding _encoding;
    private readonly bool _bom;
    public string Path { get; }
    public string Text { get; }
    internal string EncodingName => _encoding is UnicodeEncoding ? (_encoding.CodePage == 1200 ? "UTF-16 LE" : "UTF-16 BE") : _bom ? "UTF-8 BOM" : "UTF-8";
    public string? RecoveryPath { get; private set; }
    private FileEditSnapshot(string path, byte[] original, Encoding encoding, bool bom, int prefix) {
        Path = path; _original = original; _encoding = encoding; _bom = bom;
        Text = encoding.GetString(original, prefix, original.Length - prefix);
        if (Text.Contains('\0')) throw new IOException("Binary files cannot be edited as text.");
    }
    public static async Task<FileEditSnapshot> LoadAsync(string path, CancellationToken token) {
        if (new FileInfo(path).LinkTarget is not null) throw new IOException("Editing symbolic links is not supported.");
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        if (stream.Length > 1024 * 1024) throw new IOException("The built-in editor supports text files up to 1 MiB.");
        byte[] bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return FromBytes(path, bytes);
    }
    internal static FileEditSnapshot FromBytes(string path, byte[] bytes) {
        if (bytes.Length > 1024 * 1024) throw new IOException("The built-in editor supports text files up to 1 MiB.");
        Encoding encoding = new UTF8Encoding(false, true); int prefix = 0;
        if (bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) prefix = 3;
        else if (bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xfe })) { prefix = 2; encoding = new UnicodeEncoding(false, true, true); }
        else if (bytes.AsSpan().StartsWith(new byte[] { 0xfe, 0xff })) { prefix = 2; encoding = new UnicodeEncoding(true, true, true); }
        return new(path, bytes, encoding, prefix != 0, prefix);
    }
    public Task SaveAsync(string text, CancellationToken token) => SaveAsync(text, null, null, token);
    internal byte[] Encode(string text, Encoding? encoding, string? lineEnding) {
        if (lineEnding is not null) text = text.ReplaceLineEndings(lineEnding);
        else if (Text.Contains("\r\n", StringComparison.Ordinal) && !text.Contains("\r\n", StringComparison.Ordinal)) text = text.Replace("\n", "\r\n", StringComparison.Ordinal);
        if (Encoding.UTF8.GetByteCount(text) > 1024 * 1024) throw new IOException("Edited text exceeds 1 MiB.");
        byte[] content = (encoding ?? _encoding).GetBytes(text), preamble = encoding?.GetPreamble() ?? (_bom ? _encoding is UTF8Encoding ? new byte[] { 0xef, 0xbb, 0xbf } : _encoding.GetPreamble() : []);
        if (content.Length + preamble.Length > 1024 * 1024) throw new IOException("Edited text exceeds 1 MiB in its original encoding.");
        byte[] bytes = new byte[content.Length + preamble.Length];
        preamble.CopyTo(bytes, 0);
        content.CopyTo(bytes, preamble.Length);
        return bytes;
    }
    internal async Task SaveAsync(string text, Encoding? encoding, string? lineEnding, CancellationToken token) {
        if (lineEnding is not null) text = text.ReplaceLineEndings(lineEnding);
        else if (Text.Contains("\r\n", StringComparison.Ordinal) && !text.Contains("\r\n", StringComparison.Ordinal)) text = text.Replace("\n", "\r\n", StringComparison.Ordinal);
        if (Encoding.UTF8.GetByteCount(text) > 1024 * 1024) throw new IOException("Edited text exceeds 1 MiB.");
        if ((File.GetAttributes(Path) & FileAttributes.ReadOnly) != 0) throw new IOException("The file is read-only.");
        var file = new FileInfo(Path);
        if (file.LinkTarget is not null || file.Length != _original.Length) throw new IOException("File changed since it was opened. Reopen before saving.");
        var current = await LoadAsync(Path, token).ConfigureAwait(false);
        if (!current._original.AsSpan().SequenceEqual(_original)) throw new IOException("File changed since it was opened. Reopen before saving.");
        string temporary = Path + ".fullscreen-edit-" + Guid.NewGuid().ToString("N");
        byte[] content = (encoding ?? _encoding).GetBytes(text), preamble = encoding?.GetPreamble() ?? (_bom ? _encoding is UTF8Encoding ? new byte[] { 0xef, 0xbb, 0xbf } : _encoding.GetPreamble() : []);
        if (content.Length + preamble.Length > 1024 * 1024) throw new IOException("Edited text exceeds 1 MiB in its original encoding.");
        try {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true)) {
                await stream.WriteAsync(preamble, token).ConfigureAwait(false); await stream.WriteAsync(content, token).ConfigureAwait(false);
            }
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, File.GetUnixFileMode(Path));
            token.ThrowIfCancellationRequested();
            // Preserve the exact file displaced by the atomic replacement, including a racing writer's version.
            string recovery = Path + ".fullscreen-backup-" + Guid.NewGuid().ToString("N");
            File.Replace(temporary, Path, recovery);
            RecoveryPath = recovery;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
