using System.Collections;
using System.Collections.ObjectModel;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Text.Json;
using fullscreen.Files;
using fullscreen.Hosting;

namespace fullscreen.Editing;

/// <summary>Reads and saves editor files through a caller-owned PowerShell runspace.</summary>
internal sealed class RemoteEditorStore : IDisposable {
    private readonly RemoteSessionTransport _transport;
    internal RemoteEditorStore(Runspace runspace) : this(new RemoteSessionTransport(runspace)) { }
    internal RemoteEditorStore(RemoteSessionTransport transport) => _transport = transport;
    internal char Separator { get; private set; } = '/';
    internal StringComparer PathComparer => Separator == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal sealed record Snapshot(string Path, bool Exists, FileEditSnapshot Text);
    internal sealed record Completion(int Index, int Length, Match[] Matches);
    internal sealed record Match(string Text, string ListText, CompletionResultType Kind, string ToolTip);

    internal async Task<string> ResolveWorkspaceAsync(string path, CancellationToken token) {
        var result = await InvokeAsync("Workspace", path, token).ConfigureAwait(false);
        if (result.Count != 1) throw new IOException("Remote workspace returned an invalid response.");
        string separator = (string)result[0].Properties["Separator"].Value;
        if (separator is not ("/" or "\\")) throw new IOException("Remote workspace returned an invalid path separator.");
        Separator = separator[0];
        return (string)result[0].Properties["Path"].Value;
    }

    internal string Combine(string directory, string path, bool expandHome = true) {
        if (Separator == '\\') path = RemoteFileSystem.QualifyWindowsPath(directory, path);
        bool home = expandHome && (path is "~" || path is ['~', var next, ..] && next == Separator);
        bool absolute = home || path.StartsWith(Separator) ||
            (Separator == '\\' && path is [var drive, ':', '\\', ..] && char.IsLetter(drive));
        return absolute ? path : directory.TrimEnd(Separator) + Separator + path;
    }

    internal string Name(string path) {
        string value = path.TrimEnd(Separator);
        int index = value.LastIndexOf(Separator);
        return index < 0 ? value : value[(index + 1)..];
    }

    internal string Parent(string path) {
        int index = path.TrimEnd(Separator).LastIndexOf(Separator);
        if (Separator == '\\' && index == 2 && path.Length >= 3 && path[1] == ':') return path[..3];
        return index <= 0 ? (Separator == '/' ? "/" : path) : path[..index];
    }

    internal string Relative(string directory, string path) {
        string prefix = directory.TrimEnd(Separator) + Separator;
        return path.StartsWith(prefix, Separator == '/' ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : path;
    }

    internal async Task<DirectorySnapshot> ReadDirectoryAsync(string path, CancellationToken token) {
        var output = await InvokeAsync("List", path, token).ConfigureAwait(false);
        if (output.Count != 1) throw new IOException("Remote directory returned an invalid response.");
        // PSRP stringifies nested CLR objects such as FileEntry inside an array.
        return JsonSerializer.Deserialize<DirectorySnapshot>((string)output[0].BaseObject)
            ?? throw new IOException("Remote directory returned an invalid response.");
    }

    internal async Task<string[]> QuickOpenAsync(string root, CancellationToken token) {
        var output = await InvokeAsync("QuickOpen", root, token).ConfigureAwait(false);
        if (output.Count != 1) throw new IOException("Remote file search returned an invalid response.");
        return [.. Values(output[0].Properties["Files"].Value).Select(LanguagePrimitives.ConvertTo<string>)];
    }

    internal async Task<CommandCompletion?> CompleteAsync(string text, int caret, string directory, CancellationToken token) {
        var output = await InvokeAsync("Complete", directory, token, new Hashtable {
            ["Text"] = text, ["Caret"] = caret
        }).ConfigureAwait(false);
        if (output.Count != 1) return null;
        var result = JsonSerializer.Deserialize<Completion>((string)output[0].BaseObject);
        if (result is null) return null;
        var matches = new Collection<CompletionResult>();
        foreach (var item in result.Matches) {
            matches.Add(new CompletionResult(item.Text, item.ListText, item.Kind, item.ToolTip));
        }
        return new(matches, -1, result.Index, result.Length);
    }

    private static IEnumerable<object> Values(object value) {
        if (value is PSObject wrapper) value = wrapper.BaseObject;
        return value is System.Collections.IEnumerable sequence ? sequence.Cast<object>() : [value];
    }

    internal async Task<Snapshot> OpenAsync(string path, CancellationToken token) {
        var result = await InvokeAsync("Read", path, token).ConfigureAwait(false);
        if (result.Count != 1) throw new IOException("Remote file request returned an invalid response.");
        return ParseSnapshot(result[0]);
    }

    internal async Task<(string? Workspace, Snapshot? File)> OpenPathAsync(string path, CancellationToken token) {
        var result = await InvokeAsync("OpenPath", path, token).ConfigureAwait(false);
        if (result.Count != 1) throw new IOException("Remote path request returned an invalid response.");
        var item = result[0];
        return item.Properties["Separator"] is not null
            ? ((string)item.Properties["Path"].Value, null)
            : (null, ParseSnapshot(item));
    }

    private static Snapshot ParseSnapshot(PSObject item) {
        string fullPath = (string)item.Properties["Path"].Value;
        bool exists = (bool)item.Properties["Exists"].Value;
        byte[] bytes = LanguagePrimitives.ConvertTo<byte[]>(item.Properties["Content"].Value);
        string? target = item.Properties["Target"].Value as string;
        return new(fullPath, exists, FileEditSnapshot.FromBytes(fullPath, bytes, string.IsNullOrEmpty(target) ? null : target));
    }

    internal async Task<(Snapshot Snapshot, string? RecoveryPath)> SaveAsync(Snapshot snapshot, byte[] content, CancellationToken token) {
        var result = await InvokeAsync("Save", snapshot.Path, token, new Hashtable {
            ["Target"] = snapshot.Text.LinkTarget ?? "",
            ["Exists"] = snapshot.Exists,
            ["Original"] = snapshot.Text.Original,
            ["Content"] = content
        }).ConfigureAwait(false);
        string? recovery = result.Count == 0 ? null : result[0].BaseObject as string;
        return (new(snapshot.Path, true, FileEditSnapshot.FromBytes(snapshot.Path, content, snapshot.Text.LinkTarget)), recovery);
    }

    private Task<IList<PSObject>> InvokeAsync(string operation, string path, CancellationToken token, Hashtable? request = null) {
        request ??= new Hashtable();
        request["Path"] = path;
        return _transport.InvokeAsync(operation, request, token);
    }

    public void Dispose() => _transport.Dispose();
}
