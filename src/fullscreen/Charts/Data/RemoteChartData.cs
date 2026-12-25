using System.Collections;
using System.Management.Automation;
using fullscreen.Hosting;

namespace fullscreen.Charts;

/// <summary>Preserves script selectors across PSRP and evaluates calculated columns on the owning runspace.</summary>
internal static class RemoteChartData {
    // Keep only the displayed rows and the candidate being validated by the local chart.
    internal sealed class Snapshots(ObjectChartData original) {
        private readonly Dictionary<long, ObjectChartData> _snapshots = new() { [0] = original };

        internal ObjectChartData Get(long version) => _snapshots.TryGetValue(version, out var data)
            ? data : throw new InvalidDataException("The remote chart snapshot is no longer available.");

        internal void Refresh(long displayed, long version, ObjectChartData candidate) {
            var previous = Get(displayed);
            _snapshots.Clear();
            _snapshots.Add(displayed, previous);
            _snapshots.Add(version, candidate);
        }
    }

    internal static object? EncodeSelector(object? value) {
        object? selector = value is PSObject wrapped ? wrapped.BaseObject : value;
        if (selector is ScriptBlock group) {
            return new Hashtable { ["FullscreenScript"] = group.ToString() };
        }
        if (selector is IDictionary && ObjectChartProperty.Parse(selector) is { Expression: ScriptBlock script } property) {
            return new Hashtable { ["Name"] = property.Name, ["FullscreenScript"] = script.ToString() };
        }
        return value;
    }

    internal static object? DecodeSelector(object? value) {
        object? selector = value is PSObject wrapped ? wrapped.BaseObject : value;
        if (selector is not IDictionary fields || !fields.Contains("FullscreenScript")) return value;
        var script = ScriptBlock.Create(LanguagePrimitives.ConvertTo<string>(fields["FullscreenScript"]));
        return fields.Contains("Name")
            ? new Hashtable { ["Name"] = LanguagePrimitives.ConvertTo<string>(fields["Name"]), ["Expression"] = script }
            : script;
    }

    internal static string Calculate(ObjectChartData original, ObjectChartData current, Hashtable request, CancellationToken token) {
        string name = (string)request["Name"]!;
        string body = (string)request["Body"]!;
        var existing = original.Calculated.FirstOrDefault(column =>
            column.Definition.Name == name && column.Definition.Body == body);
        // Reuse the initial result and the original script block (including its closure) on refresh.
        var column = existing is not null && original == current ? existing :
            current.Calculate(existing?.Definition ?? new(name, ObjectChartProperty.ParseBody(body)), null, token);
        return PSSerializer.Serialize(new Hashtable { ["Values"] = column.Values, ["Errors"] = column.ErrorCount }, 2);
    }

    internal static ObjectChartCalculated ReadCalculation(RemoteSessionTransport transport, long version,
        ObjectChartProperty property, string? key, int count, CancellationToken token) {
        string serialized = (string)transport.InvokeActionAsync(new() {
            ["Action"] = "Calculate", ["Version"] = version, ["Name"] = property.Name, ["Body"] = property.Body
        }, token).GetAwaiter().GetResult()!;
        var result = LanguagePrimitives.ConvertTo<Hashtable>(PSSerializer.Deserialize(serialized));
        var values = LanguagePrimitives.ConvertTo<IList>(result["Values"]);
        if (values.Count != count) throw new InvalidDataException("The remote chart returned an incomplete column.");
        return new(key ?? "\0" + Guid.NewGuid().ToString("N"), property,
            [.. values.Cast<object?>().Select(value => value is PSObject wrapped ? wrapped.BaseObject : value)],
            LanguagePrimitives.ConvertTo<int>(result["Errors"]));
    }
}
