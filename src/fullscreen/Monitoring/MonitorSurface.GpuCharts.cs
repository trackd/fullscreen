using fullscreen.Charts;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Monitoring;

public sealed partial class MonitorSurface {
    private static readonly GpuColumn[] GpuGraphOrder = [
        GpuColumn.Temperature, GpuColumn.Power, GpuColumn.Decode, GpuColumn.Encode,
        GpuColumn.Render, GpuColumn.Video, GpuColumn.Compute, GpuColumn.Copy,
        GpuColumn.VideoEnhance, GpuColumn.MemoryActivity, GpuColumn.Clock
    ];

    private readonly Dictionary<(string Provider, string Id, int Index), Dictionary<GpuColumn, TimeSeries>> _gpuHistories = [];
    private readonly TimeSeries _emptyGpuHistory = new();
    private (string Provider, string Id, int Index)? _selectedGpuKey;
    private int _selectedGpu;
    private bool _customGpuColumns;
    private bool ShowGpuTable => _customGpuColumns || _firstGpuColumn > 0;

    private static (string Provider, string Id, int Index) GpuKey(GpuRow gpu, int index) =>
        string.IsNullOrEmpty(gpu.Id) ? (gpu.Provider, gpu.Name, index) : ("", gpu.Id, 0);

    private void UpdateGpuHistories(DateTimeOffset timestamp) {
        if (Frame.GpuCount == 0) {
            _gpuHistories.Clear();
            _selectedGpuKey = null;
            return;
        }

        int visible = 0;
        bool found = false;
        for (int i = 0; i < Frame.GpuCount; i++) {
            var gpu = Frame.Gpus[i];
            var key = GpuKey(gpu, i);
            if (GpuMatches(gpu)) {
                if (_selectedGpuKey == key) {
                    _selectedGpu = visible;
                    found = true;
                }
                visible++;
            }
            if (!_gpuHistories.TryGetValue(key, out var histories)) {
                _gpuHistories[key] = histories = new();
            }

            Record(GpuColumn.Utilization);
            Record(GpuColumn.UsedMemory);
            foreach (var column in GpuGraphOrder) {
                Record(column);
            }

            void Record(GpuColumn column) {
                double? value = GpuValue(gpu, (int)column);
                if (!histories.TryGetValue(column, out var history)) {
                    if (!value.HasValue && column is not (GpuColumn.Utilization or GpuColumn.UsedMemory)) {
                        return;
                    }
                    histories[column] = history = new();
                }
                history.Add(value, timestamp);
            }
        }

        if (!found) {
            _selectedGpu = Math.Clamp(_selectedGpu, 0, Math.Max(0, visible - 1));
            RememberSelectedGpu();
        }
        if (_gpuHistories.Count > Frame.GpuCount) {
            foreach (var key in _gpuHistories.Keys.ToArray()) {
                if (!Enumerable.Range(0, Frame.GpuCount).Any(i => GpuKey(Frame.Gpus[i], i) == key)) {
                    _gpuHistories.Remove(key);
                }
            }
        }
    }

    private void RememberSelectedGpu() {
        int index = SelectedGpuIndex;
        _selectedGpuKey = index < 0 ? null : GpuKey(Frame.Gpus[index], index);
    }

    private int SelectedGpuIndex {
        get {
            int selected = _selectedGpu;
            int last = -1;
            for (int i = 0; i < Frame.GpuCount; i++) {
                if (!GpuMatches(Frame.Gpus[i])) {
                    continue;
                }
                last = i;
                if (selected-- == 0) {
                    return i;
                }
            }
            return last;
        }
    }

    private Dictionary<GpuColumn, TimeSeries>? SelectedGpuHistory {
        get {
            int index = SelectedGpuIndex;
            return index < 0 ? null : _gpuHistories.GetValueOrDefault(GpuKey(Frame.Gpus[index], index));
        }
    }

    internal TimeSeries? SelectedGpuMemoryHistory => SelectedGpuHistory?[GpuColumn.UsedMemory];

    private int GpuGraphCount(int height) {
        if (height < 25 || SelectedGpuHistory is not { } histories) {
            return 0;
        }
        int count = 0;
        foreach (var column in GpuGraphOrder) {
            if (histories.ContainsKey(column) && ++count == 4) {
                break;
            }
        }
        return count;
    }

    private void GpuPanels(CellBuffer? buffer, int width, int terminalHeight) {
        int height = DetailChartHeight(terminalHeight);
        int index = SelectedGpuIndex;
        var gpu = index < 0 ? default : Frame.Gpus[index];
        var histories = SelectedGpuHistory;
        int count = GpuGraphCount(terminalHeight);
        int smallHeight = count == 0 ? 0 : Math.Clamp(height / 2, 7, 8);
        int mainHeight = height - smallHeight;
        int half = (width - 3) / 2;
        bool enginesOnly = count > 0 && SelectedGpuMemoryHistory is { HasValues: false } && gpu.TotalMemory is null;
        Draw(1, 2, enginesOnly ? width - 2 : half, mainHeight, GpuColumn.Utilization, "GPU · utilization", Purple);
        if (!enginesOnly) {
            string memory = gpu.TotalMemory is > 0
                ? $"GPU memory · {gpu.TotalMemory.Value / (double)(1UL << 30):0.##} GiB"
                : "GPU memory · bytes in use";
            Draw(half + 2, 2, width - half - 3, mainHeight, GpuColumn.UsedMemory, memory, Green);
        }
        if (count == 0 || histories is null) {
            return;
        }

        int slot = 0;
        foreach (var column in GpuGraphOrder) {
            if (!histories.ContainsKey(column)) {
                continue;
            }
            int left = 1 + slot * (width - 1) / count;
            int right = 1 + (slot + 1) * (width - 1) / count;
            string label = column switch {
                GpuColumn.Power when gpu.PowerScope is null => "Power",
                GpuColumn.Power when right - left < 21 => gpu.PowerScope + " W",
                GpuColumn.Power => "Power · " + gpu.PowerScope,
                GpuColumn.VideoEnhance when right - left < 20 => "Video proc",
                GpuColumn.MemoryActivity when right - left < 21 => "Mem activity",
                GpuColumn.VideoEnhance => "Video enhance",
                GpuColumn.MemoryActivity => "Memory activity",
                _ => column.ToString()
            };
            Style color = slot switch {
                0 or 3 => Accent,
                1 => Green,
                _ => Purple
            };
            Draw(left, 2 + mainHeight, right - left - 1, smallHeight, column, label, color);
            if (++slot == count) {
                break;
            }
        }

        void Draw(int x, int y, int w, int h, GpuColumn column, string title, Style style) {
            bool bytes = column == GpuColumn.UsedMemory;
            var history = histories?[column] ?? _emptyGpuHistory;
            double scale = column switch {
                GpuColumn.UsedMemory => gpu.TotalMemory ?? 0,
                GpuColumn.Power or GpuColumn.Clock => 0,
                _ => 100
            };
            if (buffer is null) {
                PanelChart(x, y, w, h, history, scale, style);
                return;
            }
            string unit = column switch {
                GpuColumn.Temperature => "°C",
                GpuColumn.Power => "W",
                GpuColumn.Clock => "MHz",
                _ => "%"
            };
            GraphPanel(buffer, x, y, w, h, title, history, scale, GpuValue(gpu, (int)column), style, false, bytes, unit: unit);
        }
    }

    private void RenderGpuSummary(CellBuffer buffer) {
        int top = TableTop;
        int selected = SelectedGpuIndex;
        if (selected < 0) {
            Write(buffer, 1, top, Frame.GpuStatus, Muted, Bounds.Width - 2);
            return;
        }
        Write(buffer, 1, top - 1, "↑/↓ Device · D Details · → Columns", Muted, Bounds.Width - 2);
        int offset = GpuSummaryOffset;
        int matched = 0;
        for (int i = 0; i < Frame.GpuCount; i++) {
            var gpu = Frame.Gpus[i];
            if (!GpuMatches(gpu) || matched++ < offset) {
                continue;
            }
            int y = top + matched - offset - 1;
            if (y >= Bounds.Height - Footer) {
                break;
            }
            int nameWidth = Math.Min(40, Math.Min(Bounds.Width / 2, Bounds.Width - 21));
            Write(buffer, 1, y, i == selected ? "›" : " ", Accent);
            Write(buffer, 3, y, gpu.Name, i == selected ? Accent : Body, nameWidth - 3);
            Metric(buffer, nameWidth, y, gpu.Utilization, Purple, 7);
            if (gpu.Utilization.HasValue) {
                Write(buffer, nameWidth + 7, y, "%", Muted);
            }
            Quantity(buffer, nameWidth + 10, y, gpu.UsedMemory, false, Green, Math.Min(12, Bounds.Width - nameWidth - 11));
            Write(buffer, nameWidth + 24, y, gpu.Provider, Muted, Bounds.Width - nameWidth - 25);
        }
        int detail = top + matched - offset + 1;
        if (detail < Bounds.Height - Footer) {
            var gpu = Frame.Gpus[selected];
            string info = gpu.MemoryKind ?? "";
            if (gpu.ClockMHz.HasValue) {
                info += $"   ·   Graphics clock {gpu.ClockMHz:F0} MHz";
            }
            if (gpu.Activity.Memory.HasValue) {
                info += $"   ·   Memory activity {gpu.Activity.Memory:F0}%";
            }
            if (gpu.Status is not null) {
                info += "   ·   " + gpu.Status;
            }
            Write(buffer, 3, detail, info.TrimStart(' ', '·'), Muted, Bounds.Width - 4);
        }
    }

    private int GpuSummaryOffset => Math.Clamp(_selectedGpu - PageSize + 1, 0, Math.Max(0, DetailCount - PageSize));
}
