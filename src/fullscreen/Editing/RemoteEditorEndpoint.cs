using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Text.Json;
using fullscreen.Files;
using fullscreen.Hosting;
using fullscreen.Themes;

namespace fullscreen.Editing;

/// <summary>Handles the editor's PSRP requests in the installed remote module.</summary>
internal static class RemoteEditorEndpoint {
    internal sealed record Settings(string? Language, int IndentationSize, bool UseTab, bool NoLineNumber,
        bool PassThru, int Line, int Column, bool Vim, string? Workspace);

    internal static PSObject? Edit(string path, Settings settings, Hashtable? keyBindings,
        Hashtable options, PSEventManager events, CancellationToken token) {
        var snapshot = Open(path, token);
        options["Settings"] = JsonSerializer.Serialize(settings);
        if (keyBindings is not null) options["KeyBindings"] = PSSerializer.Serialize(keyBindings, 2);
        options["Path"] = path;
        options["Content"] = snapshot.Text.Original;
        options["Target"] = snapshot.Text.LinkTarget ?? "";
        var response = RemoteSessionBridge.Open("Editor", options, events, token);
        if (response["Content"] is not byte[] edited) return Result(response, path, null);
        try {
            return Result(response, path, Save(snapshot, edited, token));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) {
            string destination = snapshot.Text.LinkTarget ?? path;
            string recovery = destination + ".fullscreen-unsaved-" + Guid.NewGuid().ToString("N");
            try {
                File.WriteAllBytes(recovery, edited);
            }
            catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException) {
                recovery = Path.Combine(Path.GetTempPath(), Path.GetFileName(recovery));
                File.WriteAllBytes(recovery, edited);
            }
            throw new IOException($"{failure.Message} Your edit is available at '{recovery}'.", failure);
        }
    }

    private static PSObject? Result(Hashtable response, string path, string? recovery) {
        if (response["Text"] is not string text) return null;
        var result = new PSObject();
        result.Properties.Add(new PSNoteProperty("Path", path));
        result.Properties.Add(new PSNoteProperty("Text", text));
        result.Properties.Add(new PSNoteProperty("Modified", response["Modified"]));
        result.Properties.Add(new PSNoteProperty("WasSaved", response["Content"] is byte[]));
        result.Properties.Add(new PSNoteProperty("RecoveryPath", recovery));
        return result;
    }

    internal static void Run(RemoteSessionTransport transport, Hashtable options, Hashtable reply,
        ThemePalette theme, bool minimal, CancellationToken token) {
        string path = (string)options["Path"]!;
        string target = (string)options["Target"]!;
        var snapshot = FileEditSnapshot.FromBytes(path, (byte[])options["Content"]!, target.Length == 0 ? null : target);
        var store = new RemoteEditorStore(transport);
        var document = EditorDocument.InteractiveRemote(store, snapshot);
        var settings = JsonSerializer.Deserialize<Settings>((string)options["Settings"]!)
            ?? throw new InvalidDataException("Invalid remote editor settings.");
        var bindings = new EditorKeyBindings(options["KeyBindings"] is { } serialized
            ? LanguagePrimitives.ConvertTo<Hashtable>(PSSerializer.Deserialize(LanguagePrimitives.ConvertTo<string>(serialized))) : null);
        string workspace = store.ResolveWorkspaceAsync(settings.Workspace ?? ".", token).GetAwaiter().GetResult();
        using var app = new CodeEditorApp([document], settings.Language, settings.IndentationSize,
            settings.UseTab, settings.NoLineNumber, settings.PassThru, settings.Line, settings.Column,
            settings.Workspace is null ? store.Parent(path) : workspace, settings.Vim, bindings, store);
        var buffer = app.Buffers[0];
        FullscreenHost.Run(app, token, theme, minimal);
        if (buffer.WasSaved) reply["Content"] = buffer.Document.SavedBytes;
        if (settings.PassThru && app.Accepted) {
            reply["Text"] = buffer.Editor.Text ?? "";
            reply["Modified"] = buffer.Modified;
        }
    }

    internal static object? Execute(string operation, Hashtable request, SessionState state, CancellationToken token) {
        string path = state.Path.GetUnresolvedProviderPathFromPSPath((string)request["Path"]!, out var provider, out _);
        if (provider.Name != "FileSystem") throw new ArgumentException("Choose a FileSystem path.");
        return operation switch {
            "Workspace" => ResolveWorkspace(path),
            "List" => JsonSerializer.Serialize(FileReader.ReadDirectory(path, token, includeParent: false)),
            "QuickOpen" => new { Files = CodeEditorApp.FindWorkspaceFiles(path, token) },
            "Complete" => Complete(path, request, state),
            "Read" => Read(path, token),
            "Save" => Save(path, request, token),
            _ => throw new ArgumentException("Unknown remote editor operation.")
        };
    }

    private static object ResolveWorkspace(string path) {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Choose an existing FileSystem workspace directory.");
        return new { Path = Path.TrimEndingDirectorySeparator(path), Separator = Path.DirectorySeparatorChar.ToString() };
    }

    private static string Complete(string path, Hashtable request, SessionState state) {
        string previous = state.Path.CurrentLocation.Path;
        state.Path.SetLocation(path);
        try {
            using var shell = PowerShell.Create(RunspaceMode.CurrentRunspace);
            shell.AddCommand("TabExpansion2").AddParameter("inputScript", request["Text"]).AddParameter("cursorColumn", request["Caret"]);
            var completion = shell.Invoke<CommandCompletion>().Single();
            return JsonSerializer.Serialize(new RemoteEditorStore.Completion(
                completion.ReplacementIndex, completion.ReplacementLength,
                [.. completion.CompletionMatches.Select(match => new RemoteEditorStore.Match(
                    match.CompletionText, match.ListItemText, match.ResultType, match.ToolTip))]));
        }
        finally {
            state.Path.SetLocation(previous);
        }
    }

    internal static RemoteEditorStore.Snapshot Open(string path, CancellationToken token) {
        if (!Directory.Exists(Path.GetDirectoryName(path))) throw new DirectoryNotFoundException("The parent directory does not exist.");
        if (Directory.Exists(path)) throw new IOException("Choose a file rather than a directory.");
        var file = new FileInfo(path);
        if (!file.Exists && file.LinkTarget is null) return new(path, false, FileEditSnapshot.FromBytes(path, []));
        return new(path, true, FileEditSnapshot.LoadAsync(path, token).GetAwaiter().GetResult());
    }

    private static object Read(string path, CancellationToken token) {
        var snapshot = Open(path, token);
        return new { snapshot.Path, snapshot.Exists, Target = snapshot.Text.LinkTarget, Content = snapshot.Text.Original };
    }

    private static string? Save(string path, Hashtable request, CancellationToken token) {
        string? target = request["Target"] as string;
        var original = FileEditSnapshot.FromBytes(path, (byte[])request["Original"]!, string.IsNullOrEmpty(target) ? null : target);
        return Save(new(path, (bool)request["Exists"]!, original), (byte[])request["Content"]!, token);
    }

    internal static string? Save(RemoteEditorStore.Snapshot snapshot, byte[] edited, CancellationToken token) {
        string path = snapshot.Path;
        var current = Open(path, token);
        if (!string.Equals(current.Text.LinkTarget, snapshot.Text.LinkTarget, StringComparison.Ordinal)) {
            throw new IOException("The remote symbolic link changed since it was opened. Reopen before saving.");
        }
        if (current.Exists != snapshot.Exists || !current.Text.Original.AsSpan().SequenceEqual(snapshot.Text.Original)) {
            throw new IOException("The remote file changed since it was opened. Reopen before saving.");
        }
        if (snapshot.Exists) {
            snapshot.Text.SaveBytesAsync(edited, token).GetAwaiter().GetResult();
            return snapshot.Text.RecoveryPath;
        }
        if (edited.Length > 1024 * 1024) throw new IOException("Edited text exceeds 1 MiB.");
        string temporary = path + ".fullscreen-edit-" + Guid.NewGuid().ToString("N");
        try {
            File.WriteAllBytes(temporary, edited);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: false);
        }
        finally {
            File.Delete(temporary);
        }
        return null;
    }
}
