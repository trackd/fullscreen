using System.Management.Automation.Remoting;
using System.Management.Automation.Runspaces;
using fullscreen.Commands;
using fullscreen.Editing;
using fullscreen.Hosting;

namespace fullscreen.Tests;

[TestClass]
public sealed class RemoteEditorStoreTests {
    [TestMethod]
    public void RecoveryFilesArePrivateAndNeverOverwriteAnExistingFile() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-recovery-").FullName;
        try {
            string path = Path.Combine(directory, "recovery");
            RemoteEditorEndpoint.WriteRecovery(path, [1, 2, 3]);
            if (!OperatingSystem.IsWindows()) {
                Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            }
            Assert.ThrowsExactly<IOException>(() => RemoteEditorEndpoint.WriteRecovery(path, [4]));
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static Runspace CreateEditorRunspace() {
        var state = InitialSessionState.CreateDefault2();
        state.ImportPSModule([typeof(ShowCodeEditorCommand).Assembly.Location]);
        var identity = new PSIdentity("Test", true, "RemoteUser", null);
        var sender = new PSSenderInfo(new PSPrincipal(identity, null), "test");
        state.Variables.Add(new SessionStateVariableEntry("PSSenderInfo", sender, "Remote editor test"));
        return RunspaceFactory.CreateRunspace(state);
    }

    [TestMethod]
    public void ClosingTheRunspaceBeforeDisposingTheBridgeIsSafe() {
        using var runspace = CreateEditorRunspace();
        runspace.Open();
        using var bridge = RemoteSessionBridge.Connect(runspace, CancellationToken.None);
        Assert.IsNotNull(bridge);
        runspace.Close();
    }

    [TestMethod]
    public async Task RemoteDocumentSavesAndDetectsConcurrentChanges() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-remote-editor-").FullName;
        using var runspace = CreateEditorRunspace();
        runspace.Open();
        try {
            string path = Path.Combine(directory, "example.txt");
            await File.WriteAllTextAsync(path, "original");
            using var store = new RemoteEditorStore(runspace);
            await store.ResolveWorkspaceAsync(directory, CancellationToken.None);
            var document = await EditorDocument.OpenRemoteAsync(store, path, CancellationToken.None);
            Assert.AreEqual("original", document.Text);
            string savePath = OperatingSystem.IsWindows() ? Path.Combine(directory, "EXAMPLE.txt") : path;
            document = await document.SaveAsync("first", savePath, CancellationToken.None);
            Assert.AreEqual("first", await File.ReadAllTextAsync(path));
            Assert.IsNotNull(document.RecoveryPath);
            Assert.AreEqual("original", await File.ReadAllTextAsync(document.RecoveryPath));
            await File.WriteAllTextAsync(path, "other");
            await Assert.ThrowsAsync<IOException>(() => document.SaveAsync("mine", path, CancellationToken.None));
            Assert.AreEqual("other", await File.ReadAllTextAsync(path));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    public async Task RemoteDocumentCreatesNewFileAndCannotOverwriteSaveAs() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-remote-editor-").FullName;
        using var runspace = CreateEditorRunspace();
        runspace.Open();
        try {
            string path = Path.Combine(directory, "new.txt");
            string existing = Path.Combine(directory, "existing.txt");
            await File.WriteAllTextAsync(existing, "keep");
            using var store = new RemoteEditorStore(runspace);
            var document = await EditorDocument.OpenRemoteAsync(store, path, CancellationToken.None);
            document = await document.SaveAsync("created", path, CancellationToken.None);
            Assert.AreEqual("created", await File.ReadAllTextAsync(path));
            await Assert.ThrowsAsync<IOException>(() => document.SaveAsync("overwrite", existing, CancellationToken.None));
            Assert.AreEqual("keep", await File.ReadAllTextAsync(existing));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    public async Task RemoteLinkSavesToTheTargetAndRejectsRetargeting() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-remote-link-").FullName;
        using var runspace = CreateEditorRunspace();
        runspace.Open();
        try {
            string path = Path.Combine(directory, "link.txt");
            string target = Path.Combine(directory, "target.txt");
            await File.WriteAllTextAsync(target, "original");
            try {
                File.CreateSymbolicLink(path, target);
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException) {
                Assert.Inconclusive($"Cannot create a symbolic link: {exception.Message}");
            }
            using var store = new RemoteEditorStore(runspace);
            var document = await EditorDocument.OpenRemoteAsync(store, path, CancellationToken.None);
            Assert.AreEqual(target, document.LinkTarget);
            document = await document.SaveAsync("saved", path, CancellationToken.None);
            Assert.AreEqual("saved", await File.ReadAllTextAsync(target));
            Assert.AreEqual(target, new FileInfo(path).LinkTarget);
            string other = Path.Combine(directory, "other.txt");
            await File.WriteAllTextAsync(other, "saved");
            File.Delete(path);
            File.CreateSymbolicLink(path, other);
            await Assert.ThrowsAsync<IOException>(() => document.SaveAsync("wrong file", path, CancellationToken.None));
            Assert.AreEqual("saved", await File.ReadAllTextAsync(other));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    public async Task RemoteWorkspaceListsAndFindsFiles() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-remote-workspace-").FullName;
        using var runspace = CreateEditorRunspace();
        runspace.Open();
        try {
            string child = Directory.CreateDirectory(Path.Combine(directory, "nested")).FullName;
            await File.WriteAllTextAsync(Path.Combine(child, "sample.ps1"), "Get-Process");
            using var store = new RemoteEditorStore(runspace);
            string resolved = await store.ResolveWorkspaceAsync(directory, CancellationToken.None);
            if (OperatingSystem.IsWindows()) {
                Assert.AreEqual(@"D:\logs\a.ps1", store.Combine(@"D:\repo", @"\logs\a.ps1"));
                Assert.AreEqual(@"D:\logs\a.ps1", store.Combine(@"D:\repo", "/logs/a.ps1"));
                Assert.AreEqual(@"\\server\share\a.ps1", store.Combine(@"D:\repo", @"\\server\share\a.ps1"));
            }
            else {
                Assert.AreEqual("/logs/a.ps1", store.Combine("/repo", "/logs/a.ps1"));
            }
            var (workspace, file) = await store.OpenPathAsync(store.Combine(resolved, "."), CancellationToken.None);
            Assert.AreEqual(resolved, workspace);
            Assert.IsNull(file);
            var (fileWorkspace, snapshot) = await store.OpenPathAsync(Path.Combine(child, "sample.ps1"), CancellationToken.None);
            Assert.IsNull(fileWorkspace);
            Assert.AreEqual("Get-Process", snapshot!.Text.Text);
            var root = await store.ReadDirectoryAsync(resolved, CancellationToken.None);
            Assert.IsTrue(root.Entries.Any(entry => entry.Name == "nested" && entry.IsDirectory));
            var entries = await store.ReadDirectoryAsync(child, CancellationToken.None);
            Assert.IsTrue(entries.Entries.Any(entry => entry.Name == "sample.ps1" && !entry.IsDirectory));
            var matches = await store.QuickOpenAsync(resolved, CancellationToken.None);
            CollectionAssert.Contains(matches, Path.Combine("nested", "sample.ps1"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
