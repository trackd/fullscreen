namespace fullscreen.Editing;

/// <summary>Filters the workspace index while retaining only a page of rendered choices.</summary>
internal sealed class EditorChoiceList {
    private readonly string[] _choices;
    private readonly List<string> _matches;
    private string? _query;

    internal EditorChoiceList(IEnumerable<string> choices) {
        _choices = choices as string[] ?? [.. choices];
        _matches = new List<string>(_choices.Length);
        Filter("");
    }

    internal IReadOnlyList<string> Matches => _matches;

    internal bool Filter(string query) {
        if (query == _query) return false;
        if (_query is not null && query.StartsWith(_query, StringComparison.OrdinalIgnoreCase)) {
            _matches.RemoveAll(value => !value.Contains(query, StringComparison.OrdinalIgnoreCase));
        }
        else {
            _matches.Clear();
            foreach (string value in _choices) {
                if (value.Contains(query, StringComparison.OrdinalIgnoreCase)) _matches.Add(value);
            }
        }
        _query = query;
        return true;
    }
}
