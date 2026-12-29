using BluetoothBatteryMonitor.Models;
using BluetoothBatteryMonitor.Services;

namespace BluetoothBatteryMonitor.UI;

internal sealed class GraphForm : Form
{
    private static readonly (string Label, TimeSpan Period)[] Periods =
    [
        ("1時間", TimeSpan.FromHours(1)),
        ("6時間", TimeSpan.FromHours(6)),
        ("24時間", TimeSpan.FromHours(24)),
        ("7日間", TimeSpan.FromDays(7)),
        ("30日間", TimeSpan.FromDays(30))
    ];

    private static readonly Color[] Palette =
    [
        Color.RoyalBlue, Color.OrangeRed, Color.SeaGreen, Color.MediumPurple,
        Color.DeepPink, Color.DarkCyan, Color.Goldenrod, Color.SlateBlue
    ];

    private readonly BatteryHistoryService _historyService;
    private readonly HistoryFileAccessService _historyFileAccess;
    private readonly BatteryGraphControl _graph = new();
    private readonly CheckedListBox _devices = new() { Width = 210, CheckOnClick = true };
    private readonly ComboBox _period = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly FlowLayoutPanel _legend = new() { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(8) };
    private IReadOnlyList<BatteryHistoryRecord> _loaded = Array.Empty<BatteryHistoryRecord>();

    internal GraphForm(BatteryHistoryService historyService, IReadOnlyList<BluetoothDeviceInfo> currentDevices)
    {
        _historyService = historyService;
        _historyFileAccess = new HistoryFileAccessService(historyService);
        Text = "バッテリー残量推移";
        Width = 920;
        Height = 560;
        MinimumSize = new Size(700, 420);
        StartPosition = FormStartPosition.CenterParent;

        foreach (var item in Periods) _period.Items.Add(item.Label);
        _period.SelectedIndex = 2;

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 235,
            FlowDirection = FlowDirection.TopDown,
            Padding = new Padding(10),
            WrapContents = false
        };
        right.Controls.Add(new Label { Text = "表示期間", AutoSize = true });
        right.Controls.Add(_period);
        right.Controls.Add(new Label { Text = "表示デバイス", AutoSize = true, Margin = new Padding(3, 14, 3, 3) });
        right.Controls.Add(_devices);
        var refresh = CreateActionButton("グラフを更新", new Padding(3, 12, 3, 3));
        var openTodayCsv = CreateActionButton("本日のCSVを開く", new Padding(3, 6, 3, 3));
        var openCsvFolder = CreateActionButton("CSV保存先を開く", new Padding(3, 6, 3, 3));
        right.Controls.Add(refresh);
        right.Controls.Add(openTodayCsv);
        right.Controls.Add(openCsvFolder);

        Controls.Add(_graph);
        Controls.Add(_legend);
        Controls.Add(right);

        foreach (BluetoothDeviceInfo device in currentDevices)
            _devices.Items.Add(new DeviceChoice(device.Id, device.Name), device.IsConnected);

        refresh.Click += (_, _) => Reload();
        openTodayCsv.Click += (_, _) => OpenTodayCsv();
        openCsvFolder.Click += (_, _) => OpenCsvFolder();
        _period.SelectedIndexChanged += (_, _) => Reload();
        _devices.ItemCheck += (_, _) => BeginInvoke(Reload);
        Shown += (_, _) => Reload();
    }

    private static Button CreateActionButton(string text, Padding margin) => new()
    {
        Text = text,
        Size = new Size(190, 30),
        Margin = margin
    };

    private void OpenTodayCsv()
    {
        try
        {
            _historyFileAccess.OpenTodayCsv(DateTime.Now);
        }
        catch (FileNotFoundException ex)
        {
            MessageBox.Show(this, $"本日分のCSV履歴ファイルがありません。\n{ex.FileName}", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            MessageBox.Show(this, $"本日のCSVファイルを開けませんでした。\n{ex.Message}", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenCsvFolder()
    {
        try
        {
            _historyFileAccess.OpenHistoryDirectory();
        }
        catch (DirectoryNotFoundException ex)
        {
            MessageBox.Show(this, ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            MessageBox.Show(this, $"CSV保存先フォルダを開けませんでした。\n{ex.Message}", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Reload()
    {
        if (_period.SelectedIndex < 0) return;
        DateTimeOffset to = DateTimeOffset.Now;
        TimeSpan period = Periods[_period.SelectedIndex].Period;
        DateTimeOffset from = to - period;
        _loaded = _historyService.Load(from, to);

        var choices = _devices.CheckedItems.Cast<DeviceChoice>().ToList();
        if (_devices.Items.Count == 0)
        {
            foreach (var group in _loaded.GroupBy(r => r.DeviceId))
                _devices.Items.Add(new DeviceChoice(group.Key, group.Last().DeviceName), true);
            choices = _devices.CheckedItems.Cast<DeviceChoice>().ToList();
        }

        var series = choices.Select((choice, index) => new BatteryGraphSeries(
            choice.Id,
            choice.Name,
            Palette[index % Palette.Length],
            _loaded.Where(r => r.DeviceId.Equals(choice.Id, StringComparison.OrdinalIgnoreCase)).ToArray()))
            .ToArray();

        _graph.From = from;
        _graph.To = to;
        _graph.GapThreshold = period.TotalHours switch
        {
            <= 1 => TimeSpan.FromMinutes(5),
            <= 24 => TimeSpan.FromMinutes(30),
            <= 24 * 7 => TimeSpan.FromHours(6),
            _ => TimeSpan.FromDays(1)
        };
        _graph.Series = series;
        _graph.Invalidate();
        UpdateLegend(series);
    }

    private void UpdateLegend(IEnumerable<BatteryGraphSeries> series)
    {
        _legend.Controls.Clear();
        foreach (BatteryGraphSeries item in series)
        {
            _legend.Controls.Add(new Label
            {
                Text = $"■ {item.DeviceName}",
                ForeColor = item.Color,
                AutoSize = true,
                Margin = new Padding(4, 2, 12, 2)
            });
        }
    }

    private sealed record DeviceChoice(string Id, string Name)
    {
        public override string ToString() => Name;
    }
}
