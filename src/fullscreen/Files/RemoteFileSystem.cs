using System.Collections;
using System.Management.Automation;
using System.Text.Json;
using fullscreen.Hosting;
using fullscreen.Themes;

namespace fullscreen.Files;

/// <summary>File manager requests use the remote provider and the remote platform's path rules.</summary>
internal sealed class RemoteFileSystem(RemoteSessionTransport transport, char separator, string home) {
    internal StringComparer Comparer => separator == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    internal string Home => home;
    internal string Name(string path) {
        string trimmed = path.TrimEnd(separator);
        return trimmed[(trimmed.LastIndexOf(separator) + 1)..];
    }

    internal string? Parent(string path) {
        int index = path.TrimEnd(separator).LastIndexOf(separator);
        if (index < 0) return null;
        if (index == 0) return "/";
        if (separator == '\\' && path.StartsWith(@"\\", StringComparison.Ordinal) && index == path.IndexOf(separator, 2)) return null;
        if (index == 2 && separator == '\\' && path[1] == ':') return path[..3];
        return path[..index];
    }

    internal static string QualifyWindowsPath(string directory, string path) {
        path = path.Replace('/', '\\');
        if (path.StartsWith('\\') && !path.StartsWith(@"\\", StringComparison.Ordinal)
            && directory.Length > 1 && directory[1] == ':') {
            return directory[..2] + path;
        }
        return path;
    }

    internal string Resolve(string directory, string path) {
        if (separator == '\\') path = QualifyWindowsPath(directory, path);
        if (path == "~") return Home;
        if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal)) {
            return Home.TrimEnd(separator) + separator + path[2..];
        }
        if (path.StartsWith(separator) || (separator == '\\' && path.Length > 1 && path[1] == ':')) return path;
        return directory.TrimEnd(separator) + separator + path;
    }

    internal sealed record Settings(string Path, string? Right, bool File, bool Hidden, FileSort Sort, bool Descending, bool Preview);
    internal sealed record Selection(string Directory, string[] Paths);
    internal sealed record Result(string[] Failed, string? Error);

    internal static Selection Open(Settings settings, Hashtable options, PSEventManager events, CancellationToken token) {
        options["Settings"] = JsonSerializer.Serialize(settings);
        options["Separator"] = Path.DirectorySeparatorChar.ToString();
        options["Home"] = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var response = RemoteSessionBridge.Open("Files", options, events, token, Execute);
        return JsonSerializer.Deserialize<Selection>((string)response["Selection"]!)
            ?? throw new InvalidDataException("Invalid remote file selection.");
    }

    internal static void Run(RemoteSessionTransport transport, Hashtable options, Hashtable reply,
        ThemePalette theme, bool minimal, CancellationToken token) {
        var settings = JsonSerializer.Deserialize<Settings>((string)options["Settings"]!)
            ?? throw new InvalidDataException("Invalid remote file manager settings.");
        var remote = new RemoteFileSystem(transport, ((string)options["Separator"]!)[0], (string)options["Home"]!);
        if (settings.Right is { } right) {
            using var commander = new CommanderApp(settings.Path, right, settings.Hidden, remote);
            FullscreenHost.Run(commander, token, (bool)options["Classic"]! ? CommanderSurface.ClassicTheme : theme, minimal);
            reply["Selection"] = JsonSerializer.Serialize(new Selection(commander.CurrentPath, commander.ChosenPaths));
        }
        else {
            using var app = new FileManagerApp(settings.Path, settings.Hidden, settings.Sort, settings.Descending,
                settings.Preview, minimal, false, remote, settings.File);
            FullscreenHost.Run(app, token, theme, minimal);
            reply["Selection"] = JsonSerializer.Serialize(new Selection(app.CurrentPath, app.ChosenPaths));
        }
    }

    private static object? Execute(Hashtable request, CancellationToken token) {
        string path = (string)request["Path"]!;
        switch (request["Action"]) {
            case "List":
                return JsonSerializer.Serialize(FileReader.ReadDirectory(path, token, (bool)request["Parent"]!));
            case "Preview":
                var entry = JsonSerializer.Deserialize<FileEntry>((string)request["Entry"]!);
                var preview = FileReader.ReadPreviewAsync(entry, (bool)request["Hidden"]!, token).GetAwaiter().GetResult();
                return JsonSerializer.Serialize(preview);
            case "Operate":
                var operation = JsonSerializer.Deserialize<FileOperation>((string)request["OperationData"]!)
                    ?? throw new ArgumentException("Invalid file operation.");
                return JsonSerializer.Serialize(FileManagerApp.ExecuteOperationAsync(operation, token).GetAwaiter().GetResult());
            case "Delete":
                var paths = JsonSerializer.Deserialize<string[]>((string)request["Paths"]!)!;
                return JsonSerializer.Serialize(CommanderApp.DeleteAsync(paths, path, token).GetAwaiter().GetResult());
            case "Exists":
                return Directory.Exists(path);
            default:
                throw new ArgumentException("Unknown remote file operation.");
        }
    }

    private async Task<T> ReadAsync<T>(Hashtable request, CancellationToken token) {
        var result = await transport.InvokeActionAsync(request, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>((string)result!) ?? throw new InvalidDataException("Invalid remote file response.");
    }

    internal Task<DirectorySnapshot> ListAsync(string path, bool parent, CancellationToken token) =>
        ReadAsync<DirectorySnapshot>(new() { ["Action"] = "List", ["Path"] = path, ["Parent"] = parent }, token);

    internal Task<FilePreview> PreviewAsync(FileEntry entry, bool hidden, CancellationToken token) =>
        ReadAsync<FilePreview>(new() {
            ["Action"] = "Preview", ["Path"] = entry.FullPath, ["Entry"] = JsonSerializer.Serialize(entry), ["Hidden"] = hidden
        }, token);

    internal Task<Result> OperateAsync(FileOperation operation, CancellationToken token) =>
        ReadAsync<Result>(new() {
            ["Action"] = "Operate", ["Path"] = operation.Directory, ["OperationData"] = JsonSerializer.Serialize(operation)
        }, token);

    internal Task<Result> DeleteAsync(string[] paths, string parent, CancellationToken token) =>
        ReadAsync<Result>(new() { ["Action"] = "Delete", ["Path"] = parent, ["Paths"] = JsonSerializer.Serialize(paths) }, token);

    internal async Task<bool> ExistsAsync(string path, CancellationToken token) =>
        (bool)(await transport.InvokeActionAsync(new() { ["Action"] = "Exists", ["Path"] = path }, token).ConfigureAwait(false))!;
}
