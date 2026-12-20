using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;

namespace fullscreen.Editing;

/// <summary>Copies completion metadata from a busy caller without executing a nested pipeline.</summary>
internal sealed class PowerShellCompletionSession {
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly Dictionary<string, string> _functions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object?> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ModuleFile> _modules = [];
    private readonly Dictionary<string, Completer> _custom = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Completer> _native = new(StringComparer.OrdinalIgnoreCase);
    private readonly PSLanguageMode _languageMode;
    private sealed record Completer(string Definition, string? ModuleName);
    private sealed record ModuleFile(string Path, string Base, string Name);

    private PowerShellCompletionSession(PSLanguageMode languageMode) => _languageMode = languageMode;

    // PowerShell exposes registration but no public enumeration API for registered completers.
    // These engine members also provide the visible command tables without invoking discovery or module autoloading.
    private static object? Property(object? instance, string name) => instance?.GetType().GetProperty(name, Internal)?.GetValue(instance);
    private static object? Call(object? instance, string name) => instance?.GetType().GetMethod(name, Internal, Type.EmptyTypes)?.Invoke(instance, null);
    private static object? Context(Runspace runspace) => Property(runspace, "ExecutionContext");

    internal static PowerShellCompletionSession? Capture(Runspace? caller) {
        if (caller is null || Context(caller) is not { } context) return null;
        var snapshot = new PowerShellCompletionSession(Property(context, "LanguageMode") is PSLanguageMode mode ? mode : PSLanguageMode.ConstrainedLanguage);
        var state = Property(context, "TopLevelSessionState") ?? Property(context, "EngineSessionState");
        if (Property(state, "ModuleTable") is IDictionary<string, PSModuleInfo> modules) {
            foreach (var module in modules.Values) {
                if (module.Path is not { Length: > 0 } path || !Path.IsPathFullyQualified(path)) continue;
                if (!snapshot._modules.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase))) {
                    snapshot._modules.Add(new(path, module.ModuleBase, module.Name));
                }
            }
        }
        var modulePaths = snapshot._modules.Select(module => module.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Call(state, "GetFunctionTable") is IDictionary<string, FunctionInfo> functions) {
            foreach (var function in functions.Values) {
                if (function.Module is { Path: { Length: > 0 } path } && modulePaths.Contains(path)) continue;
                if ((function.Options & ScopedItemOptions.Private) == 0) snapshot._functions[function.Name] = function.Definition;
            }
        }
        if (Call(state, "GetAliasTable") is IDictionary<string, AliasInfo> aliases) {
            foreach (var alias in aliases.Values) {
                if ((alias.Options & ScopedItemOptions.Private) == 0) snapshot._aliases[alias.Name] = alias.Definition;
            }
        }
        if (Call(state, "GetVariableTable") is IDictionary<string, PSVariable> variables) {
            foreach (var variable in variables.Values) {
                if ((variable.Options & (ScopedItemOptions.Private | ScopedItemOptions.Constant)) != 0) continue;
                if (variable.GetType() != typeof(PSVariable)) continue;
                object? value = variable.Value;
                if (value is PSObject wrapped) value = wrapped.BaseObject;
                if (IsScalar(value)) snapshot._variables[variable.Name] = value;
                else if (value is object?[] items && items.Length <= 4096 && items.All(IsScalar)) snapshot._variables[variable.Name] = items.Clone();
            }
        }
        CaptureCompleters(context, "CustomArgumentCompleters", snapshot._custom);
        CaptureCompleters(context, "NativeArgumentCompleters", snapshot._native);
        return snapshot;
    }

    private static bool IsScalar(object? value) => value is null or string or bool or char or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal or DateTime or DateTimeOffset or TimeSpan or Guid or Version;

    private static void CaptureCompleters(object context, string property, Dictionary<string, Completer> destination) {
        if (Property(context, property) is not IDictionary<string, ScriptBlock> registered) return;
        foreach (var (key, script) in registered) destination[key] = new(script.ToString(), script.Module?.Name);
    }

    internal InitialSessionState CreateInitialState() {
        var initial = InitialSessionState.CreateDefault2();
        initial.LanguageMode = _languageMode;
        // Import modules before overlaying the caller's functions and aliases, so local overrides win.
        var reserved = initial.Variables.Select(variable => variable.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in _variables) {
            if (!reserved.Contains(name)) initial.Variables.Add(new SessionStateVariableEntry(name, value, ""));
        }
        return initial;
    }

    internal void Initialize(Runspace runspace, CancellationToken token) {
        using var pipeline = PowerShell.Create();
        pipeline.Runspace = runspace;
        foreach (var module in _modules) {
            token.ThrowIfCancellationRequested();
            string manifest = Path.Combine(module.Base, module.Name + ".psd1");
            string path = File.Exists(manifest) ? manifest : module.Path;
            if (!File.Exists(path)) continue;
            pipeline.Commands.Clear();
            pipeline.AddCommand("Microsoft.PowerShell.Core\\Import-Module").AddParameter("Name", path).AddParameter("Global").AddParameter("ErrorAction", ActionPreference.SilentlyContinue);
            Invoke(pipeline, token);
        }
        token.ThrowIfCancellationRequested();
        var functions = _functions.ToDictionary(pair => pair.Key, pair => ScriptBlock.Create(pair.Value), StringComparer.OrdinalIgnoreCase);
        pipeline.Commands.Clear();
        pipeline.AddScript("""
            param($functions, $aliases)
            foreach ($entry in $functions.GetEnumerator()) {
                Microsoft.PowerShell.Management\Set-Item -LiteralPath ('Function:global:' + $entry.Key) -Value $entry.Value -ErrorAction SilentlyContinue
            }
            foreach ($entry in $aliases.GetEnumerator()) {
                Microsoft.PowerShell.Utility\Set-Alias -Name $entry.Key -Value $entry.Value -Scope Global -ErrorAction SilentlyContinue
            }
            """, useLocalScope: true).AddArgument(functions).AddArgument(_aliases);
        Invoke(pipeline, token);
        if (Context(runspace) is not { } context) return;
        var targetModules = Property(Property(context, "TopLevelSessionState"), "ModuleTable") as IDictionary<string, PSModuleInfo>;
        RestoreCompleters(context, "CustomArgumentCompleters", _custom, targetModules);
        RestoreCompleters(context, "NativeArgumentCompleters", _native, targetModules);
    }

    private static void Invoke(PowerShell pipeline, CancellationToken token) {
        pipeline.Streams.Error.Clear();
        var task = pipeline.InvokeAsync();
        using var registration = token.Register(() => { try { _ = pipeline.StopAsync(null, null); } catch (InvalidPowerShellStateException) { } });
        try { task.GetAwaiter().GetResult(); }
        catch (RuntimeException) when (!token.IsCancellationRequested) { }
        token.ThrowIfCancellationRequested();
    }

    private static void RestoreCompleters(object context, string property, Dictionary<string, Completer> completers, IDictionary<string, PSModuleInfo>? modules) {
        if (completers.Count == 0) return;
        var member = context.GetType().GetProperty(property, Internal);
        if (member is null) return;
        var registered = member.GetValue(context) as IDictionary<string, ScriptBlock> ?? new Dictionary<string, ScriptBlock>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, completer) in completers) {
            if (registered.TryGetValue(key, out var existing) && existing.ToString() == completer.Definition) continue;
            var script = ScriptBlock.Create(completer.Definition);
            // Binary modules can register completers but do not have a script session state to bind to.
            var module = modules?.Values.FirstOrDefault(module => module.SessionState is not null &&
                string.Equals(module.Name, completer.ModuleName, StringComparison.OrdinalIgnoreCase));
            registered[key] = module is null ? script : module.NewBoundScriptBlock(script);
        }
        member.SetValue(context, registered);
    }
}
