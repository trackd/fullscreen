using System.Text;

namespace fullscreen.Files;

/// <summary>Bounded UTF text editing with encoding preservation and stale-content checks.</summary>
public sealed class FileEditSnapshot {
    private readonly byte[] _original;
    private readonly Encoding _encoding;
    private readonly bool _bom;
    public string Path { get; }
    internal string? LinkTarget { get; private init; }
    public string Text { get; }
    internal string EncodingName => _encoding is UnicodeEncoding ? (_encoding.CodePage == 1200 ? "UTF-16 LE" : "UTF-16 BE") : _bom ? "UTF-8 BOM" : "UTF-8";
    public string? RecoveryPath { get; private set; }
    private FileEditSnapshot(string path, byte[] original, Encoding encoding, bool bom, int prefix) {
        Path = path; _original = original; _encoding = encoding; _bom = bom;
        Text = encoding.GetString(original, prefix, original.Length - prefix);
        if (Text.Contains('\0')) throw new IOException("Binary files cannot be edited as text.");
    }
    private static string? ResolveLink(string path) {
        var link = new FileInfo(path);
        if (link.LinkTarget is null) {
            return null;
        }
        var target = link.ResolveLinkTarget(returnFinalTarget: true);
        if (target is null || !File.Exists(target.FullName)) {
            throw new IOException("The symbolic link must point to an existing file.");
        }
        return target.FullName;
    }
    public static async Task<FileEditSnapshot> LoadAsync(string path, CancellationToken token) {
        string? target = ResolveLink(path);
        await using var stream = new FileStream(target ?? path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        if (stream.Length > 1024 * 1024) throw new IOException("The built-in editor supports text files up to 1 MiB.");
        byte[] bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return FromBytes(path, bytes, target);
    }
    internal static FileEditSnapshot FromBytes(string path, byte[] bytes, string? linkTarget = null) {
        if (bytes.Length > 1024 * 1024) throw new IOException("The built-in editor supports text files up to 1 MiB.");
        Encoding encoding = new UTF8Encoding(false, true); int prefix = 0;
        if (bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) prefix = 3;
        else if (bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xfe })) { prefix = 2; encoding = new UnicodeEncoding(false, true, true); }
        else if (bytes.AsSpan().StartsWith(new byte[] { 0xfe, 0xff })) { prefix = 2; encoding = new UnicodeEncoding(true, true, true); }
        return new(path, bytes, encoding, prefix != 0, prefix) { LinkTarget = linkTarget };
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
        string destination = LinkTarget ?? Path;
        if (!FileManagerModel.PathComparer.Equals(ResolveLink(Path), LinkTarget)) {
            throw new IOException("The symbolic link changed since it was opened. Reopen before saving.");
        }
        if ((File.GetAttributes(destination) & FileAttributes.ReadOnly) != 0) throw new IOException("The file is read-only.");
        var file = new FileInfo(destination);
        if (file.LinkTarget is not null || file.Length != _original.Length) throw new IOException("File changed since it was opened. Reopen before saving.");
        var current = await LoadAsync(Path, token).ConfigureAwait(false);
        if (!FileManagerModel.PathComparer.Equals(current.LinkTarget, LinkTarget) || !current._original.AsSpan().SequenceEqual(_original)) throw new IOException("File changed since it was opened. Reopen before saving.");
        string temporary = destination + ".fullscreen-edit-" + Guid.NewGuid().ToString("N");
        byte[] content = (encoding ?? _encoding).GetBytes(text), preamble = encoding?.GetPreamble() ?? (_bom ? _encoding is UTF8Encoding ? new byte[] { 0xef, 0xbb, 0xbf } : _encoding.GetPreamble() : []);
        if (content.Length + preamble.Length > 1024 * 1024) throw new IOException("Edited text exceeds 1 MiB in its original encoding.");
        try {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true)) {
                await stream.WriteAsync(preamble, token).ConfigureAwait(false); await stream.WriteAsync(content, token).ConfigureAwait(false);
            }
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, File.GetUnixFileMode(destination));
            token.ThrowIfCancellationRequested();
            if (!FileManagerModel.PathComparer.Equals(ResolveLink(Path), LinkTarget)) {
                throw new IOException("The symbolic link changed since it was opened. Reopen before saving.");
            }
            // Preserve the exact file displaced by the atomic replacement, including a racing writer's version.
            string recovery = destination + ".fullscreen-backup-" + Guid.NewGuid().ToString("N");
            File.Replace(temporary, destination, recovery);
            RecoveryPath = recovery;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
