using System.Text.Json;

namespace fullscreen.Development;

public sealed partial class AzureDevOpsBackend {
    private async Task<string> ReadPullDiff(string repository, ReviewedPull pull, PullFile file, CancellationToken token) {
        string oldPath = file.OriginalPath.Length > 0 ? file.OriginalPath : file.Path;
        bool added = file.Change.Equals("add", StringComparison.OrdinalIgnoreCase);
        bool deleted = file.Change.Equals("delete", StringComparison.OrdinalIgnoreCase);
        if (file.Binary) {
            return file.Path + "\nBinary file. Open the pull request in your browser.";
        }
        if (file.Change.Contains("rename", StringComparison.OrdinalIgnoreCase) && file.OriginalPath.Length == 0) {
            return file.Path + "\nFile contents unavailable for comparison. Open the pull request in your browser.";
        }

        async Task<string?> Read(string path, string commit) {
            string resource = $"git/repositories/{E(repository)}/items?path={E(path)}&versionDescriptor.version={E(commit)}" +
                "&versionDescriptor.versionType=commit&includeContent=true&includeContentMetadata=true&resolveLfs=false";
            var item = await Get(Api(resource), token).ConfigureAwait(false);
            var content = P(item, "content");
            if (P(P(item, "contentMetadata"), "isBinary").ValueKind == JsonValueKind.True
                || content.ValueKind != JsonValueKind.String) {
                return null;
            }
            string text = content.GetString()!;
            return text.Length <= 512 * 1024 && !text.Contains('\0') ? text : null;
        }

        string? before = added ? "" : await Read(oldPath, pull.Common).ConfigureAwait(false);
        string? after = before is null ? null : deleted ? "" : await Read(file.Path, pull.Source).ConfigureAwait(false);
        if (before is null || after is null) {
            return file.Path + "\nBinary, oversized or unavailable content. Open the pull request in your browser.";
        }
        return UnifiedDiff.Create(added ? "/dev/null" : "a" + oldPath, deleted ? "/dev/null" : "b" + file.Path,
            before, after, token);
    }
}
