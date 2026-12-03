using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace fullscreen.Monitoring;

internal sealed class ResourceSampler(string procRoot = "/proc", string sysRoot = "/sys") : IDisposable {
    private readonly Dictionary<int, ulong[]> _cpu = [];
    private readonly ulong[] _ticks = new ulong[8];
    private readonly double[] _load = new double[3];
    private byte[] _proc = new byte[32768];
    private readonly Dictionary<int, double> _frequencies = [];
    private readonly List<CpuCore> _cores = [];
    private readonly HashSet<int> _active = [];
    private readonly List<int> _removed = [];
    private byte[]? _pagingBuffer;
    private byte[]? _macBoot;
    private byte[]? _macPhysical;
    private byte[]? _macSwap;
    private readonly byte[] _small = new byte[256];
    private readonly Dictionary<int, CorePaths> _paths = [];
    private readonly HashSet<(uint Package, uint Core)> _topology = [];
    private sealed class CorePaths(string root) {
        internal string Frequency { get; } = Path.Combine(root, "cpufreq/scaling_cur_freq");
        internal string Package { get; } = Path.Combine(root, "topology/physical_package_id");
        internal string Core { get; } = Path.Combine(root, "topology/core_id");
    }

    private ByteWindow ReadSmall(string path) {
        if (!File.Exists(path)) {
            return default;
        }
        try {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1);
            int length = 0;
            while (length < _small.Length) {
                int count = stream.Read(_small, length, _small.Length - length);
                if (count == 0) {
                    return new ByteWindow(_small, 0, length).TrimWhitespace();
                }
                length += count;
            }
            return default;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            return default;
        }
    }

    private ByteWindow ReadBytes(string path) {
        try {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int length = 0;
            while (true) {
                int count = stream.Read(_proc, length, _proc.Length - length);
                if (count == 0) {
                    return new(_proc, 0, length);
                }
                length += count;
                if (length == _proc.Length) {
                    if (length == 4 * 1024 * 1024) {
                        return default;
                    }
                    Array.Resize(ref _proc, _proc.Length * 2);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            return default;
        }
    }

    private static double? Decimal(ByteWindow bytes) {
        double value = 0, divisor = 1;
        bool fraction = false, digits = false;
        // Procfs decimal counters are ASCII, unsigned, and never use exponents.
        for (int i = 0; i < bytes.Length; i++) {
            byte digit = bytes[i];
            if (digit is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') {
                break;
            }
            if (digit == '.' && !fraction) {
                fraction = true;
                continue;
            }
            if (digit < '0' || digit > '9') {
                return null;
            }
            digits = true;
            value = value * 10 + digit - '0';
            if (fraction) {
                divisor *= 10;
            }
        }
        double result = value / divisor;
        return digits && Compat.IsFinite(result) ? result : null;
    }
    private string? _name;
    private int? _physicalCores;
    private NativeCounterSet? _windows;
    private static readonly string[] CpuCounters = ["% Processor Time", "% User Time", "% Privileged Time", "Processor Frequency"];
    internal void Sample(CollectorFrame frame, bool cpu, bool memory) {
        frame.CpuDetails = null;
        frame.MemoryDetails = null;
        if (!cpu) {
            _cpu.Clear();
            _paths.Clear();
            _cores.Clear();
        }
        try {
            if (Platform.IsLinux()) {
                Linux(frame, cpu, memory);
            }
            else if (Platform.IsWindows()) {
                Windows(frame, cpu, memory);
            }
            else if (Platform.IsMacOS()) {
                Mac(frame, cpu, memory);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException) { }
    }
    internal void Linux(CollectorFrame frame, bool cpu, bool memory) {
        if (cpu) {
            _cores.Clear();
            _frequencies.Clear();
            _active.Clear();
            int? processorId = null;
            foreach (var entry in ReadBytes(Path.Combine(procRoot, "cpuinfo")).Split((byte)'\n')) {
                int colon = entry.IndexOf((byte)':');
                if (colon < 0) {
                    continue;
                }
                var key = entry[..colon].TrimWhitespace();
                var value = entry[(colon + 1)..].TrimWhitespace();
                if (_name is null && (key.StartsWith("model name") || key.StartsWith("Hardware"))) {
                    _name = value.Utf8().Trim();
                }
                if (key.Length == 9 && key.StartsWith("processor")) {
                    processorId = ByteNumbers.TryParse(value, out uint id, out _) && id <= int.MaxValue ? (int)id : null;
                }
                else if (key.Length == 7 && key.StartsWith("cpu MHz") && processorId.HasValue && Decimal(value) is { } mhz) {
                    _frequencies[processorId.Value] = mhz;
                }
            }
            _name ??= "CPU";
            foreach (var line in ReadBytes(Path.Combine(procRoot, "stat")).Split((byte)'\n')) {
                var fields = line.SplitWhitespace();
                if (!fields.MoveNext()) {
                    continue;
                }
                var label = fields.Current;
                if (label.Length <= 3 || !label.StartsWith("cpu") || !ByteNumbers.TryParse(label[3..], out uint identity, out int used)
                    || used != label.Length - 3 || identity > int.MaxValue) {
                    continue;
                }
                int count = 0;
                Array.Clear(_ticks, 0, _ticks.Length);
                while (fields.MoveNext()) {
                    var field = fields.Current;
                    if (count == _ticks.Length) {
                        break;
                    }
                    _ticks[count++] = ByteNumbers.TryParse(field, out ulong value, out int consumed) && consumed == field.Length ? value : 0;
                }
                if (count < 4) {
                    continue;
                }
                int id = (int)identity;
                if (!_paths.TryGetValue(id, out var paths)) {
                    paths = new(Path.Combine(sysRoot, "devices/system/cpu/cpu" + id));
                    _paths.Add(id, paths);
                }
                double? mhz = Decimal(ReadSmall(paths.Frequency)) / 1000;
                mhz ??= _frequencies.TryGetValue(id, out double fallback) ? fallback : null;
                _cores.Add(CpuDelta(id, _ticks, mhz, count));
                _active.Add(id);
            }
            _removed.Clear();
            foreach (int id in _cpu.Keys) {
                if (!_active.Contains(id)) {
                    _removed.Add(id);
                }
            }
            foreach (int id in _removed) {
                _cpu.Remove(id);
                _paths.Remove(id);
            }
            int loadCount = 0;
            Array.Clear(_load, 0, _load.Length);
            foreach (var field in ReadBytes(Path.Combine(procRoot, "loadavg")).SplitWhitespace()) {
                if (field.IsEmpty) {
                    continue;
                }
                if (loadCount == 3) {
                    break;
                }
                _load[loadCount++] = Decimal(field) ?? double.NaN;
            }
            var uptimeBytes = ReadBytes(Path.Combine(procRoot, "uptime"));
            int uptimeEnd = uptimeBytes.IndexOf((byte)' ');
            double? uptime = Decimal(uptimeEnd < 0 ? uptimeBytes : uptimeBytes[..uptimeEnd]);
            var cores = _cores;
            _topology.Clear();
            foreach (var core in cores) {
                var paths = _paths[core.Id];
                bool packageValid = ByteNumbers.TryParse(ReadSmall(paths.Package), out uint package, out _);
                bool coreValid = ByteNumbers.TryParse(ReadSmall(paths.Core), out uint identity, out _);
                if (packageValid && coreValid) {
                    _topology.Add((package, identity));
                }
            }
            frame.CpuDetails = new(_name, cores.ToArray(), Temperatures(Path.Combine(sysRoot, "class/hwmon"), Path.Combine(sysRoot, "class/thermal")), uptime,
                loadCount > 0 && !double.IsNaN(_load[0]) ? _load[0] : null,
                loadCount > 1 && !double.IsNaN(_load[1]) ? _load[1] : null,
                loadCount > 2 && !double.IsNaN(_load[2]) ? _load[2] : null, _topology.Count > 0 ? _topology.Count : null);
        }
        if (memory) {
            var pressure = ReadBytes(Path.Combine(procRoot, "pressure/memory"));
            double? some = Pressure(pressure, "some"), full = Pressure(pressure, "full");
            frame.MemoryDetails = LinuxMemory(ReadBytes(Path.Combine(procRoot, "meminfo")), some, full);
        }
    }
    internal static double? Pressure(string text, string category) => Pressure(Encoding.UTF8.GetBytes(text), category);
    private static double? Pressure(ByteWindow text, string category) {
        foreach (var line in text.Split((byte)'\n')) {
            if (!line.StartsWith(category) || line.Length <= category.Length || line[category.Length] > ' ') {
                continue;
            }
            foreach (var field in line[category.Length..].SplitWhitespace()) {
                if (field.StartsWith("avg10=")) {
                    double? value = Decimal(field[6..]);
                    return value is >= 0 and <= 100 ? value : null;
                }
            }
        }
        return null;
    }
    internal CpuCore CpuDelta(int id, ulong[] ticks, double? mhz = null, int count = -1) {
        count = count < 0 ? ticks.Length : count;
        _cpu.TryGetValue(id, out ulong[]? previous);
        if (previous is null || previous.Length != count) {
            previous = new ulong[count];
            Array.Copy(ticks, previous, count);
            _cpu[id] = previous;
            return new(id, null, Megahertz: mhz);
        }
        double total = 0, user = 0, system = 0, idle = 0, wait = 0, steal = 0;
        bool reset = false;
        for (int i = 0; i < count; i++) {
            reset |= ticks[i] < previous[i];
            double delta = ticks[i] >= previous[i] ? ticks[i] - previous[i] : 0;
            previous[i] = ticks[i];
            total += delta;
            switch (i) {
                case 0 or 1:
                    user += delta;
                    break;
                case 2 or 5 or 6:
                    system += delta;
                    break;
                case 3:
                    idle += delta;
                    break;
                case 4:
                    idle += delta;
                    wait = delta;
                    break;
                case 7:
                    steal = delta;
                    break;
            }
        }
        if (reset || total <= 0) {
            return new(id, null, Megahertz: mhz);
        }
        double scale = 100 / total;
        return new(id, 100 - idle * scale, user * scale, system * scale,
            count > 4 ? wait * scale : null, count > 7 ? steal * scale : null, mhz);
    }
    internal static MemoryDetails LinuxMemory(string text) => LinuxMemory(Encoding.UTF8.GetBytes(text));
    private static MemoryDetails LinuxMemory(ByteWindow bytes, double? some = null, double? full = null) {
        ulong? swap = SystemSampler.ReadKilobytes(bytes, "SwapTotal:"), freeSwap = SystemSampler.ReadKilobytes(bytes, "SwapFree:");
        ulong? cache = SystemSampler.ReadKilobytes(bytes, "Cached:"), reclaim = SystemSampler.ReadKilobytes(bytes, "SReclaimable:"), shared = SystemSampler.ReadKilobytes(bytes, "Shmem:");
        return new(SystemSampler.ReadKilobytes(bytes, "MemFree:"), cache.HasValue ? cache + (reclaim ?? 0) - Math.Min(cache.Value + (reclaim ?? 0), shared ?? 0) : null,
            swap, swap.HasValue && freeSwap <= swap ? swap - freeSwap : null, SystemSampler.ReadKilobytes(bytes, "Committed_AS:"), SystemSampler.ReadKilobytes(bytes, "CommitLimit:"),
            Scope: "Linux; cache includes reclaimable slab and excludes shmem; commit is reserved virtual memory",
            PressureSome10: some, PressureFull10: full);
    }
    internal static TemperatureReading[] Temperatures(string root, string? thermalRoot = null) {
        var result = new List<TemperatureReading>();
        try {
            foreach (string monitor in Directory.EnumerateDirectories(root, "hwmon*")) {
                string name = Read(Path.Combine(monitor, "name"));
                // CPU sensors only: do not attribute GPU, motherboard or drive sensors to the CPU.
                if (name is not ("coretemp" or "k10temp" or "zenpower" or "cpu_thermal" or "k8temp")) {
                    continue;
                }
                foreach (string input in Directory.EnumerateFiles(monitor, "temp*_input")) {
                    double? value = Number(Read(input)) / 1000;
                    if (value is not (>= -20 and <= 150)) {
                        continue;
                    }
                    string label = Read(input.Replace("_input", "_label"));
                    result.Add(new(name + " · " + (label.Length > 0 ? label : Path.GetFileName(input)), value.Value));
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        // Thermal zones often back the same hwmon readings. Use them only as a fallback,
        // and only with an explicit CPU identity; ACPI zones are not necessarily CPU sensors.
        if (result.Count == 0 && thermalRoot is not null) {
            try {
                foreach (string zone in Directory.EnumerateDirectories(thermalRoot, "thermal_zone*")) {
                    string type = Read(Path.Combine(zone, "type"));
                    if (type is not ("x86_pkg_temp" or "cpu-thermal" or "cpu_thermal")) {
                        continue;
                    }
                    double? value = Number(Read(Path.Combine(zone, "temp"))) / 1000;
                    if (value is >= -20 and <= 150) {
                        result.Add(new(type + " · " + Path.GetFileName(zone), value.Value));
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return result.ToArray();
    }
    private void Windows(CollectorFrame frame, bool cpu, bool memory) {
        if (cpu) {
            _windows ??= new(CpuCounters.Select(counter => "\\Processor Information(*)\\" + counter));
            var values = _windows.Sample();
            Dictionary<string, double> ReadCounter(int index) => values.TryGetValue("\\Processor Information(*)\\" + CpuCounters[index], out var data) ? data : [];
            var usage = ReadCounter(0);
            double? Get(int index, string id) => ReadCounter(index).TryGetValue(id, out double value) ? value : null;
            _name ??= WindowsCpuName();
            var cores = values.Values.SelectMany(data => data.Keys).Distinct().Where(id => !id.Contains("_Total")).OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => {
                    string[] identity = id.Split(',');
                    int logical = identity.Length == 2 && int.TryParse(identity[0], out int group) && int.TryParse(identity[1], out int processor) ? group * 64 + processor : -1;
                    return new CpuCore(logical, Get(0, id) is { } busy ? Compat.Clamp(busy, 0, 100) : null, Get(1, id), Get(2, id), Megahertz: Get(3, id));
                }).Where(core => core.Id >= 0).OrderBy(core => core.Id).ToArray();
            _physicalCores ??= WindowsPhysicalCores();
            frame.CpuDetails = new(_name, cores, [], GetTickCount64() / 1000d, PhysicalCores: _physicalCores);
        }
        if (memory) {
            var info = new PerformanceInfo { Size = (uint)Marshal.SizeOf<PerformanceInfo>() };
            if (GetPerformanceInfo(ref info, info.Size)) {
                ulong page = (ulong)info.PageSize;
                var paging = WindowsPaging(page);
                frame.MemoryDetails = new(Cached: (ulong)info.SystemCache * page, SwapTotal: paging.Total, SwapUsed: paging.Used, Committed: (ulong)info.CommitTotal * page,
                    CommitLimit: (ulong)info.CommitLimit * page, Scope: "Windows; available RAM includes standby pages; commit limit is RAM plus paging capacity");
            }
        }
    }
    private static unsafe int? WindowsPhysicalCores() {
        uint size = 0;
        _ = GetLogicalProcessorInformationEx(0, null, ref size);
        if (size == 0 || size > 16 * 1024 * 1024) {
            return null;
        }
        var bytes = new byte[size];
        fixed (byte* pointer = bytes) {
            if (!GetLogicalProcessorInformationEx(0, pointer, ref size)) {
                return null;
            }
        }
        int offset = 0, cores = 0;
        while (offset + 8 <= size) {
            uint length = BitConverter.ToUInt32(bytes, offset + 4);
            if (length < 8 || length > size - offset) {
                return null;
            }
            if (BitConverter.ToUInt32(bytes, offset) == 0) {
                cores++;
            }
            offset += (int)length;
        }
        return cores > 0 ? cores : null;
    }
    private (ulong? Total, ulong? Used) WindowsPaging(ulong page) {
        _pagingBuffer ??= new byte[65536];
        for (int size = _pagingBuffer.Length; size <= 4 * 1024 * 1024; size *= 2) {
            if (_pagingBuffer.Length < size) {
                Array.Resize(ref _pagingBuffer, size);
            }
            var bytes = _pagingBuffer;
            int status = NtQuerySystemInformation(18, bytes, (uint)size, out uint returned);
            if (status == unchecked((int)0xc0000004)) {
                continue;
            }
            if (status < 0 || returned > size) {
                return (null, null);
            }
            ulong total = 0, used = 0;
            int offset = 0;
            if (returned == 0) {
                return (0, 0);
            }
            while (offset + 16 <= returned) {
                uint next = BitConverter.ToUInt32(bytes, offset);
                total += BitConverter.ToUInt32(bytes, offset + 4) * page;
                used += BitConverter.ToUInt32(bytes, offset + 8) * page;
                if (next == 0) {
                    return (total, used);
                }
                if (next < 16 || next > returned - offset) {
                    return (null, null);
                }
                offset += (int)next;
            }
            return (null, null);
        }
        return (null, null);
    }
    private static string WindowsCpuName() {
        var text = new char[512];
        uint bytes = 1024;
        return RegGetValueW(unchecked((nint)(int)0x80000002), "HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", "ProcessorNameString",
            2, 0, text, ref bytes) == 0 ? new string(text).TrimEnd('\0').Trim() : "CPU";
    }
    private unsafe void Mac(CollectorFrame frame, bool cpu, bool memory) {
        if (cpu) {
            if (_name is null) {
                byte[] name = new byte[256];
                nuint length = (nuint)name.Length;
                _name = sysctlbyname("machdep.cpu.brand_string", name, ref length, 0, 0) == 0 ? Encoding.UTF8.GetString(name, 0, (int)length).TrimEnd('\0') : "Apple CPU";
            }
            uint host = mach_host_self();
            var cores = new List<CpuCore>();
            nint data = 0;
            uint size = 0;
            try {
                if (host_processor_info(host, 2, out uint count, out data, out size) == 0 && count <= 65536 && size >= count * 4) {
                    uint* ticks = (uint*)data;
                    for (int i = 0; i < count; i++) {
                        _ticks[0] = ticks[i * 4];
                        _ticks[1] = ticks[i * 4 + 3];
                        _ticks[2] = ticks[i * 4 + 1];
                        _ticks[3] = ticks[i * 4 + 2];
                        cores.Add(CpuDelta(i, _ticks, count: 4));
                    }
                }
            }
            finally {
                if (data != 0) {
                    _ = vm_deallocate(mach_task_self(), data, (nuint)size * 4);
                }
                _ = mach_port_deallocate(mach_task_self(), host);
            }
            double[] load = _load;
            int loads = getloadavg(load, 3);
            int bootLength = MacValue("kern.boottime", ref _macBoot, 16), physicalLength = MacValue("hw.physicalcpu", ref _macPhysical, 4);
            double? uptime = bootLength >= 8 ? Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - BitConverter.ToInt64(_macBoot!, 0)) : null;
            frame.CpuDetails = new(_name, cores.ToArray(), [], uptime, loads > 0 ? load[0] : null, loads > 1 ? load[1] : null,
                loads > 2 ? load[2] : null, physicalLength == 4 ? BitConverter.ToInt32(_macPhysical!, 0) : null);
        }
        if (memory) {
            uint host = mach_host_self();
            try {
                uint* values = stackalloc uint[64];
                uint count = 64;
                if (host_statistics64(host, 4, values, ref count) == 0 && count >= 36 && host_page_size(host, out uint page) == 0) {
                    int swapLength = MacValue("vm.swapusage", ref _macSwap, 32);
                    frame.MemoryDetails = new(Free: (ulong)values[0] * page, Cached: (ulong)values[34] * page,
                        SwapTotal: swapLength >= 24 ? BitConverter.ToUInt64(_macSwap!, 0) : null, SwapUsed: swapLength >= 24 ? BitConverter.ToUInt64(_macSwap!, 16) : null,
                        Compressed: (ulong)values[32] * page, Wired: (ulong)values[3] * page,
                        Scope: "macOS; cache is file-backed pages; compressed is physical compressor storage; available RAM is estimated from free + inactive pages");
                }
            }
            finally {
                _ = mach_port_deallocate(mach_task_self(), host);
            }
        }
    }
    private static int MacValue(string name, ref byte[]? data, int size) {
        data ??= new byte[size];
        nuint length = (nuint)size;
        if (sysctlbyname(name, data, ref length, 0, 0) != 0 || length > (nuint)size) {
            return 0;
        }
        return (int)length;
    }
    internal static string Read(string path) {
        try {
            return File.ReadAllText(path).Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            return "";
        }
    }
    internal static string[] Fields(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    internal static double? Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && Compat.IsFinite(value) ? value : null;
    private static ulong ParseUnsigned(string text) => ulong.TryParse(text, out ulong value) ? value : 0;
    public void Dispose() => _windows?.Dispose();
    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInfo {
        internal uint Size;
        internal nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        internal uint HandleCount, ProcessCount, ThreadCount;
    }
    [DllImport("psapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(ref PerformanceInfo info, uint size);
    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern unsafe bool GetLogicalProcessorInformationEx(int relationship, byte* buffer, ref uint length);
    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int kind, [Out] byte[] buffer, uint size, out uint returned);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegGetValueW(nint key, string subkey, string value, uint flags, nint type, [Out] char[] data, ref uint size);
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern uint mach_host_self();
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern uint mach_task_self();
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern int mach_port_deallocate(uint task, uint name);
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern int vm_deallocate(uint task, nint address, nuint size);
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern int host_processor_info(uint host, int flavor, out uint count, out nint info, out uint size);
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern int getloadavg([Out] double[] values, int count);
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern unsafe int host_statistics64(uint host, int flavor, uint* info, ref uint count);
    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern int host_page_size(uint host, out uint size);
    [DllImport("/usr/lib/libSystem.B.dylib", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern int sysctlbyname(string name, [Out] byte[] data, ref nuint size, nint newData, nuint newSize);
}
