using System.Management.Automation;
using System.Management.Automation.Runspaces;
using fullscreen.Files;

namespace fullscreen.Editing;

/// <summary>Reads and saves editor files through a caller-owned PowerShell runspace.</summary>
internal sealed class RemoteEditorStore(Runspace runspace) : IDisposable {
    private const int MaximumBytes = 1024 * 1024;
    private readonly SemaphoreSlim _gate = new(1, 1);
    internal char Separator { get; private set; } = '/';
    internal StringComparer PathComparer => Separator == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private const string WorkspaceScript = """
        param([string]$RequestedPath)
        if ($PSVersionTable.PSVersion -lt [version]'7.2') { throw 'Remote editing requires PowerShell 7.2 or newer on the remote computer.' }
        $provider = $null
        $drive = $null
        $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RequestedPath, [ref]$provider, [ref]$drive)
        if ($provider.Name -ne 'FileSystem' -or -not [System.IO.Directory]::Exists($path)) { throw 'Choose an existing FileSystem workspace directory.' }
        [PSCustomObject]@{ Path = [System.IO.Path]::TrimEndingDirectorySeparator($path); Separator = [string][System.IO.Path]::DirectorySeparatorChar }
        """;
    private const string ListScript = """
        param([string]$Path)
        $entries = [System.Collections.Generic.List[object]]::new()
        $truncated = $false
        foreach ($item in [System.IO.DirectoryInfo]::new($Path).EnumerateFileSystemInfos()) {
            if ($entries.Count -eq 100000) { $truncated = $true; break }
            try {
                $attributes = $item.Attributes
                $directory = ($attributes -band [System.IO.FileAttributes]::Directory) -ne 0
                $entries.Add([PSCustomObject]@{
                    FullPath = $item.FullName; Name = $item.Name; IsDirectory = $directory
                    IsLink = $null -ne $item.LinkTarget
                    Length = if ($directory) { [long]0 } else { [long]$item.Length }
                    Modified = $item.LastWriteTimeUtc
                    Hidden = ($attributes -band [System.IO.FileAttributes]::Hidden) -ne 0 -or $item.Name.StartsWith('.')
                })
            }
            catch [System.IO.IOException] { }
            catch [System.UnauthorizedAccessException] { }
        }
        [PSCustomObject]@{ Entries = $entries.ToArray(); Truncated = $truncated }
        """;
    private const string QuickOpenScript = """
        param([string]$Root)
        $options = [System.IO.EnumerationOptions]::new()
        $options.IgnoreInaccessible = $true
        $options.AttributesToSkip = [System.IO.FileAttributes]::ReparsePoint -bor [System.IO.FileAttributes]::Hidden -bor [System.IO.FileAttributes]::System
        $pending = [System.Collections.Generic.Queue[string]]::new()
        $files = [System.Collections.Generic.List[string]]::new()
        $pending.Enqueue($Root)
        while ($pending.Count -gt 0 -and $files.Count -lt 10000) {
            $directory = $pending.Dequeue()
            foreach ($file in [System.IO.Directory]::EnumerateFiles($directory, '*', $options)) {
                $files.Add([System.IO.Path]::GetRelativePath($Root, $file))
                if ($files.Count -eq 10000) { break }
            }
            foreach ($child in [System.IO.Directory]::EnumerateDirectories($directory, '*', $options)) {
                if ([System.IO.Path]::GetFileName($child) -notin '.git', '.local', 'node_modules', 'bin', 'obj') { $pending.Enqueue($child) }
            }
        }
        [PSCustomObject]@{ Files = $files.ToArray() }
        """;
    private const string CompletionScript = """
        param([string]$Text, [int]$Caret, [string]$Directory)
        Microsoft.PowerShell.Management\Push-Location -LiteralPath $Directory
        try {
            $completion = TabExpansion2 -inputScript $Text -cursorColumn $Caret
            $matches = @($completion.CompletionMatches | ForEach-Object {
                [PSCustomObject]@{ Text = $_.CompletionText; ListText = $_.ListItemText; Kind = [int]$_.ResultType; ToolTip = $_.ToolTip }
            })
            [PSCustomObject]@{ Index = $completion.ReplacementIndex; Length = $completion.ReplacementLength; Matches = $matches }
        }
        finally { Microsoft.PowerShell.Management\Pop-Location }
        """;
    private const string ReadScript = """
        param([string]$RequestedPath)
        if ($PSVersionTable.PSVersion -lt [version]'7.2') { throw 'Remote editing requires PowerShell 7.2 or newer on the remote computer.' }
        $provider = $null
        $drive = $null
        $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RequestedPath, [ref]$provider, [ref]$drive)
        if ($provider.Name -ne 'FileSystem') { throw 'Choose a FileSystem path.' }
        if (-not [System.IO.Directory]::Exists([System.IO.Path]::GetDirectoryName($path))) { throw 'The parent directory does not exist.' }
        $file = [System.IO.FileInfo]::new($path)
        $target = $null
        if ($null -ne $file.LinkTarget) {
            $target = $file.ResolveLinkTarget($true).FullName
            if (-not [System.IO.File]::Exists($target)) { throw 'The symbolic link must point to an existing file.' }
            $file = [System.IO.FileInfo]::new($target)
        }
        if ([System.IO.Directory]::Exists($path)) { throw 'Choose a file rather than a directory.' }
        $exists = $file.Exists
        $bytes = [byte[]]::new(0)
        if ($exists) {
            $stream = [System.IO.FileStream]::new($file.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
            try {
                if ($stream.Length -gt 1MB) { throw 'The built-in editor supports files up to 1 MiB.' }
                $bytes = [byte[]]::new([int]$stream.Length)
                $stream.ReadExactly($bytes, 0, $bytes.Length)
            }
            finally { $stream.Dispose() }
        }
        [PSCustomObject]@{ Path = $path; Target = $target; Exists = $exists; Content = [Convert]::ToBase64String($bytes) }
        """;
    private const string WriteScript = """
        param([string]$Path, [string]$ExpectedTarget, [bool]$Existed, [string]$OriginalContent, [string]$NewContent)
        $original = [Convert]::FromBase64String($OriginalContent)
        $edited = [Convert]::FromBase64String($NewContent)
        $link = [System.IO.FileInfo]::new($Path)
        $actualTarget = if ($null -ne $link.LinkTarget) { $link.ResolveLinkTarget($true).FullName } else { '' }
        if ($actualTarget -cne $ExpectedTarget) { throw 'The remote symbolic link changed since it was opened. Reopen before saving.' }
        if ($ExpectedTarget) { $Path = $ExpectedTarget }
        $current = [System.IO.FileInfo]::new($Path)
        if ($null -ne $current.LinkTarget -or $current.Exists -ne $Existed) { throw 'The remote file changed since it was opened. Reopen before saving.' }
        if ($Existed) {
            if ($current.IsReadOnly) { throw 'The remote file is read-only.' }
            if ($current.Length -ne $original.Length) { throw 'The remote file changed since it was opened. Reopen before saving.' }
            $stream = [System.IO.FileStream]::new($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
            try {
                if ($stream.Length -ne $original.Length) { throw 'The remote file changed since it was opened. Reopen before saving.' }
                $bytes = [byte[]]::new([int]$stream.Length)
                $stream.ReadExactly($bytes, 0, $bytes.Length)
            }
            finally { $stream.Dispose() }
            if (-not [System.Linq.Enumerable]::SequenceEqual([byte[]]$bytes, [byte[]]$original)) { throw 'The remote file changed since it was opened. Reopen before saving.' }
        }
        $temporary = $Path + '.fullscreen-edit-' + [guid]::NewGuid().ToString('N')
        try {
            $stream = [System.IO.FileStream]::new($temporary, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
            try { $stream.Write($edited, 0, $edited.Length) }
            finally { $stream.Dispose() }
            if ($Existed) {
                if (-not [System.OperatingSystem]::IsWindows()) { [System.IO.File]::SetUnixFileMode($temporary, [System.IO.File]::GetUnixFileMode($Path)) }
                $recovery = $Path + '.fullscreen-backup-' + [guid]::NewGuid().ToString('N')
                [System.IO.File]::Replace($temporary, $Path, $recovery)
                $backup = [System.IO.FileInfo]::new($recovery)
                if ($backup.Length -ne $original.Length) {
                    throw "The remote file changed during save. Your edit was written; the displaced version is at '$recovery'."
                }
                $stream = [System.IO.FileStream]::new($recovery, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
                try {
                    if ($stream.Length -ne $original.Length) { throw "The remote file changed during save. Your edit was written; the displaced version is at '$recovery'." }
                    $displaced = [byte[]]::new([int]$stream.Length)
                    $stream.ReadExactly($displaced, 0, $displaced.Length)
                }
                finally { $stream.Dispose() }
                if (-not [System.Linq.Enumerable]::SequenceEqual([byte[]]$displaced, [byte[]]$original)) {
                    throw "The remote file changed during save. Your edit was written; the displaced version is at '$recovery'."
                }
                $recovery
            }
            else { [System.IO.File]::Move($temporary, $Path, $false) }
        }
        finally { if ([System.IO.File]::Exists($temporary)) { [System.IO.File]::Delete($temporary) } }
        """;

    internal sealed record Snapshot(string Path, bool Exists, byte[] Bytes, FileEditSnapshot Text);

    internal async Task<string> ResolveWorkspaceAsync(string path, CancellationToken token) {
        var result = await InvokeAsync(WorkspaceScript, token, path).ConfigureAwait(false);
        if (result.Count != 1) throw new IOException("Remote workspace returned an invalid response.");
        string separator = (string)result[0].Properties["Separator"].Value;
        if (separator is not ("/" or "\\")) throw new IOException("Remote workspace returned an invalid path separator.");
        Separator = separator[0];
        return (string)result[0].Properties["Path"].Value;
    }

    internal string Combine(string directory, string path) {
        bool absolute = path.StartsWith('~') || (Separator == '/' ? path.StartsWith('/') :
            path.StartsWith('\\') || path.StartsWith('/') || (path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/'));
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
        var output = await InvokeAsync(ListScript, token, path).ConfigureAwait(false);
        if (output.Count != 1) throw new IOException("Remote directory returned an invalid response.");
        var result = output[0];
        var entries = new List<FileEntry>();
        foreach (object value in Values(result.Properties["Entries"].Value)) {
            var entry = PSObject.AsPSObject(value);
            entries.Add(new(LanguagePrimitives.ConvertTo<string>(entry.Properties["FullPath"].Value), LanguagePrimitives.ConvertTo<string>(entry.Properties["Name"].Value),
                LanguagePrimitives.ConvertTo<bool>(entry.Properties["IsDirectory"].Value), LanguagePrimitives.ConvertTo<bool>(entry.Properties["IsLink"].Value),
                LanguagePrimitives.ConvertTo<long>(entry.Properties["Length"].Value),
                LanguagePrimitives.ConvertTo<DateTime>(entry.Properties["Modified"].Value), LanguagePrimitives.ConvertTo<bool>(entry.Properties["Hidden"].Value)));
        }
        return new(path, [.. entries], [], LanguagePrimitives.ConvertTo<bool>(result.Properties["Truncated"].Value));
    }

    internal async Task<string[]> QuickOpenAsync(string root, CancellationToken token) {
        var output = await InvokeAsync(QuickOpenScript, token, root).ConfigureAwait(false);
        if (output.Count != 1) throw new IOException("Remote file search returned an invalid response.");
        return [.. Values(output[0].Properties["Files"].Value).Select(LanguagePrimitives.ConvertTo<string>)];
    }

    internal async Task<CommandCompletion?> CompleteAsync(string text, int caret, string directory, CancellationToken token) {
        var output = await InvokeAsync(CompletionScript, token, text, caret, directory).ConfigureAwait(false);
        if (output.Count != 1) return null;
        var result = output[0];
        var matches = new System.Collections.ObjectModel.Collection<CompletionResult>();
        foreach (object value in Values(result.Properties["Matches"].Value)) {
            var item = PSObject.AsPSObject(value);
            matches.Add(new CompletionResult((string)item.Properties["Text"].Value, (string)item.Properties["ListText"].Value,
                (CompletionResultType)LanguagePrimitives.ConvertTo<int>(item.Properties["Kind"].Value), (string)item.Properties["ToolTip"].Value));
        }
        return new(matches, -1, LanguagePrimitives.ConvertTo<int>(result.Properties["Index"].Value), LanguagePrimitives.ConvertTo<int>(result.Properties["Length"].Value));
    }

    private static IEnumerable<object> Values(object value) {
        if (value is PSObject wrapper) value = wrapper.BaseObject;
        return value is System.Collections.IEnumerable sequence ? sequence.Cast<object>() : [value];
    }

    internal async Task<Snapshot> OpenAsync(string path, CancellationToken token) {
        var result = await InvokeAsync(ReadScript, token, path).ConfigureAwait(false);
        if (result.Count != 1) throw new IOException("Remote file request returned an invalid response.");
        var item = result[0];
        string fullPath = (string)item.Properties["Path"].Value;
        bool exists = (bool)item.Properties["Exists"].Value;
        string content = (string)item.Properties["Content"].Value;
        if (content.Length > (MaximumBytes + 2) / 3 * 4) throw new IOException("The built-in editor supports files up to 1 MiB.");
        byte[] bytes = Convert.FromBase64String(content);
        return new(fullPath, exists, bytes, FileEditSnapshot.FromBytes(fullPath, bytes, item.Properties["Target"].Value as string));
    }

    internal async Task<(Snapshot Snapshot, string? RecoveryPath)> SaveAsync(Snapshot snapshot, byte[] content, CancellationToken token) {
        var result = await InvokeAsync(WriteScript, token, snapshot.Path, snapshot.Text.LinkTarget ?? "", snapshot.Exists,
            Convert.ToBase64String(snapshot.Bytes), Convert.ToBase64String(content)).ConfigureAwait(false);
        string? recovery = result.Count == 0 ? null : result[0].BaseObject as string;
        return (new(snapshot.Path, true, content, FileEditSnapshot.FromBytes(snapshot.Path, content, snapshot.Text.LinkTarget)), recovery);
    }

    private async Task<PSDataCollection<PSObject>> InvokeAsync(string script, CancellationToken token, params object[] arguments) {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try { return await Task.Run(() => {
        token.ThrowIfCancellationRequested();
        if (runspace.RunspaceStateInfo.State != RunspaceState.Opened || runspace.RunspaceAvailability != RunspaceAvailability.Available) {
            throw new InvalidOperationException("The remote session must be open and available.");
        }
        using var shell = PowerShell.Create();
        shell.Runspace = runspace;
        shell.AddScript(script, useLocalScope: true);
        foreach (object argument in arguments) shell.AddArgument(argument);
        var pending = shell.BeginInvoke();
        while (!pending.AsyncWaitHandle.WaitOne(50)) {
            if (token.IsCancellationRequested) {
                shell.BeginStop(null, null);
                token.ThrowIfCancellationRequested();
            }
        }
        PSDataCollection<PSObject> output;
        try { output = shell.EndInvoke(pending); }
        catch (RuntimeException error) when (!token.IsCancellationRequested) { throw new IOException(error.Message, error); }
        if (shell.HadErrors) throw new IOException(shell.Streams.Error[0].ToString());
        return output;
        }, token).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    public void Dispose() => _gate.Dispose();
}
