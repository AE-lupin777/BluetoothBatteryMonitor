using BluetoothBatteryMonitor.Models;
using BluetoothBatteryMonitor.Services;

namespace BluetoothBatteryMonitor.UI;

internal sealed class MainForm : Form
{
    private readonly BluetoothBatteryService _batteryService = new();
    private readonly SettingsService _settingsService;
    private readonly BatteryHistoryService _historyService;
    private readonly BatteryEstimateService _estimateService = new();
    private readonly Button _settingsButton = new()
    {
        Text = "設定",
        AutoSize = true
    };
    private readonly Button _graphButton = new()
    {
        Text = "履歴グラフ",
        AutoSize = true
    };
    private readonly AppSettings _settings;
    private readonly bool _startMinimized;
    private readonly bool _isIsolatedTestMode;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30_000 };
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly NotifyIcon _notifyIcon = new() { Visible = true };
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly ToolStripMenuItem _deviceMenu = new("表示デバイス");
    private readonly ToolStripMenuItem _startupMenu = new("Windows起動時に実行") { CheckOnClick = true };
    private readonly ComboBox _deviceCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360 };
    private readonly ListView _deviceList = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
    private readonly Label _statusLabel = new() { AutoSize = true, Text = "起動中..." };
    private readonly Button _refreshButton = new() { Text = "今すぐ更新", AutoSize = true };
    private readonly CheckBox _startupCheckBox = new() { Text = "Windows起動時に自動実行", AutoSize = true };
    private IReadOnlyList<BluetoothDeviceInfo> _devices = Array.Empty<BluetoothDeviceInfo>();
    private IReadOnlyDictionary<string, BatteryEstimate> _estimates =
        new Dictionary<string, BatteryEstimate>(StringComparer.OrdinalIgnoreCase);
    private Icon? _currentIcon;
    private bool _isExiting;
    private bool _suppressSelection;

    // Bluetoothデバイスの接続順序管理
    private readonly List<string> _connectionOrder = new();

    // 前回の接続状態
    private readonly HashSet<string> _previousConnectedIds = new();

    // 初回取得完了フラグ
    private bool _connectionTrackingInitialized;

    // 新規接続による自動選択対象
    private string? _autoSelectDeviceId;

    internal MainForm(bool startMinimized, string? dataDirectory = null)
    {
        _startMinimized = startMinimized;
        _isIsolatedTestMode = dataDirectory is not null;
        _settingsService = new SettingsService(dataDirectory);
        _historyService = new BatteryHistoryService(dataDirectory is null
            ? null
            : Path.Combine(dataDirectory, "History"));
        _settings = _settingsService.Load();

        _settings.MeasurementIntervalSeconds = Math.Clamp(
            _settings.MeasurementIntervalSeconds, 1, 3600);

        _settings.HistoryIntervalSeconds = Math.Clamp(
            _settings.HistoryIntervalSeconds,
            _settings.MeasurementIntervalSeconds,
            3600);

        _settings.HistoryRetentionDays = Math.Clamp(
            _settings.HistoryRetentionDays, 1, 365);

        _settings.MinimumEstimateMinutes = Math.Clamp(
            _settings.MinimumEstimateMinutes, 1, 1440);

        _timer.Interval =
            _settings.MeasurementIntervalSeconds * 1000;

        InitializeWindow();
        InitializeTray();
        WireEvents();
    }

    private void InitializeWindow()
    {
        Text = "Bluetooth Battery Monitor";
        Width = 970;
        Height = 430;
        MinimumSize = new Size(760, 330);
        StartPosition = FormStartPosition.CenterScreen;

        _deviceList.Columns.Add("デバイス", 240);
        _deviceList.Columns.Add("状態", 100);
        _deviceList.Columns.Add("バッテリー", 110);
        _deviceList.Columns.Add("消費速度", 110);
        _deviceList.Columns.Add("残り使用時間", 150);
        _deviceList.Columns.Add("更新時刻", 130);

        var topPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10),
            WrapContents = true
        };
        topPanel.Controls.Add(new Label { Text = "トレイ表示:", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        topPanel.Controls.Add(_deviceCombo);
        topPanel.Controls.Add(_refreshButton);
        topPanel.Controls.Add(_startupCheckBox);
        topPanel.Controls.Add(_settingsButton);
        topPanel.Controls.Add(_graphButton);

        var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 38, Padding = new Padding(10, 8, 10, 4) };
        bottomPanel.Controls.Add(_statusLabel);

        Controls.Add(_deviceList);
        Controls.Add(bottomPanel);
        Controls.Add(topPanel);
    }

    private void InitializeTray()
    {
        _currentIcon = TrayIconRenderer.Create(null, false);
        _notifyIcon.Icon = _currentIcon;
        _notifyIcon.Text = "Bluetooth Battery Monitor - 取得待ち";

        _trayMenu.Items.Add("画面を開く", null, (_, _) => ShowWindow());
        _trayMenu.Items.Add("今すぐ更新", null, async (_, _) => await RefreshDevicesAsync());
        _trayMenu.Items.Add(_deviceMenu);

        _trayMenu.Items.Add("設定", null, (_, _) =>
        {
            ShowWindow();
            ShowSettings();
        });

        _trayMenu.Items.Add(_startupMenu);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("終了", null, (_, _) => ExitApplication());
        _notifyIcon.ContextMenuStrip = _trayMenu;
    }

    private void WireEvents()
    {
        Load += async (_, _) =>
        {
            bool startupEnabled = _isIsolatedTestMode
                ? _settings.StartWithWindows
                : StartupService.IsEnabled();
            _settings.StartWithWindows = startupEnabled;
            _startupCheckBox.Checked = startupEnabled;
            _startupMenu.Checked = startupEnabled;
            _startupCheckBox.Enabled = !_isIsolatedTestMode;
            _startupMenu.Enabled = !_isIsolatedTestMode;
            if (_startMinimized) BeginInvoke(Hide);
            await RefreshDevicesAsync();
            _timer.Start();
        };
        FormClosing += (_, e) =>
        {
            if (!_isExiting)
            {
                e.Cancel = true;
                Hide();
                _notifyIcon.ShowBalloonTip(1500, "Bluetooth Battery Monitor",
                    "バックグラウンドで監視を続けます。", ToolTipIcon.Info);
            }
        };
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) Hide();
        };
        _notifyIcon.DoubleClick += (_, _) => ShowWindow();
        _refreshButton.Click += async (_, _) => await RefreshDevicesAsync();
        _settingsButton.Click += (_, _) => ShowSettings();
        _graphButton.Click += (_, _) => ShowGraph();
        _timer.Tick += async (_, _) => await RefreshDevicesAsync();
        _deviceCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressSelection || _deviceCombo.SelectedItem is not BluetoothDeviceInfo selected) return;
            SelectDevice(selected.Id);
        };
        _startupCheckBox.CheckedChanged += (_, _) =>
        {
            if (_startupCheckBox.Checked == _settings.StartWithWindows) return;
            ChangeStartup(_startupCheckBox.Checked);
        };
        _startupMenu.CheckedChanged += (_, _) =>
        {
            if (_startupMenu.Checked == _settings.StartWithWindows) return;
            ChangeStartup(_startupMenu.Checked);
        };
    }

    private async Task RefreshDevicesAsync()
    {
        if (!await _refreshLock.WaitAsync(0)) return;
        try
        {
            _refreshButton.Enabled = false;
            _statusLabel.Text = "Bluetoothデバイスを確認しています...";
            IReadOnlyList<BluetoothDeviceInfo> devices = await Task.Run(_batteryService.GetDevices);
            _devices = devices;

            // バッテリー履歴の記録
            try
            {
                _historyService.Record(_devices, _settings);
            }
            catch (Exception ex)
            {
                // 履歴保存に失敗しても通常の監視は継続する
                AppLog.Write(ex);
            }

            UpdateEstimates();

            // Bluetoothデバイスの接続順序を更新
            UpdateConnectionOrder();

            RefreshControls();
            CheckLowBatteryNotifications();

            _statusLabel.Text = devices.Count == 0
                ? $"対象デバイスなし（{DateTime.Now:HH:mm:ss}）"
                : $"{devices.Count}台を確認（{DateTime.Now:HH:mm:ss}）" +
                $"／測定間隔：{_settings.MeasurementIntervalSeconds}秒";
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            _statusLabel.Text = $"更新失敗（{DateTime.Now:HH:mm:ss}）。次回も監視を継続します。";
            UpdateTrayIcon(null);
        }
        finally
        {
            _refreshButton.Enabled = true;
            _refreshLock.Release();
        }
    }

    private void RefreshControls()
    {
        _deviceList.BeginUpdate();
        try
        {
            _deviceList.Items.Clear();
            foreach (BluetoothDeviceInfo device in _devices)
            {
                var item = new ListViewItem(device.Name);
                item.SubItems.Add(device.StatusText);
                item.SubItems.Add(device.BatteryText);
                BatteryEstimate estimate = _estimates.TryGetValue(device.Id, out BatteryEstimate? value)
                    ? value
                    : BatteryEstimate.Unavailable;
                item.SubItems.Add(estimate.ConsumptionRateText);
                item.SubItems.Add(estimate.RemainingTimeText);
                item.SubItems.Add(device.UpdatedAt.LocalDateTime.ToString("HH:mm:ss"));
                item.ForeColor = device.IsConnected ? SystemColors.WindowText : SystemColors.GrayText;
                _deviceList.Items.Add(item);
            }
        }
        finally
        {
            _deviceList.EndUpdate();
        }

        string? selectedId = ResolveSelectedDeviceId();
        _suppressSelection = true;
        try
        {
            _deviceCombo.DataSource = null;
            _deviceCombo.DataSource = _devices.ToList();
            _deviceCombo.SelectedItem = _devices.FirstOrDefault(d => d.Id == selectedId);
        }
        finally
        {
            _suppressSelection = false;
        }

        RebuildTrayDeviceMenu(selectedId);
        UpdateTrayIcon(_devices.FirstOrDefault(d => d.Id == selectedId));
    }

    // Bluetoothデバイスの接続順序を管理する
    private void UpdateConnectionOrder()
    {
        var connectedDevices = _devices
            .Where(d => d.IsConnected)
            .ToList();

        var connectedIds = connectedDevices
            .Select(d => d.Id)
            .ToHashSet();

        // 切断されたデバイスを接続順序から削除
        _connectionOrder.RemoveAll(id => !connectedIds.Contains(id));

        // 新規接続されたデバイスを末尾に追加
        foreach (var device in connectedDevices)
        {
            if (!_previousConnectedIds.Contains(device.Id))
            {
                _connectionOrder.Remove(device.Id);
                _connectionOrder.Add(device.Id);

                // 初回取得時は自動切り替えを行わない
                if (_connectionTrackingInitialized &&
                    device.BatteryPercent.HasValue)
                {
                    _autoSelectDeviceId = device.Id;
                }
            }
        }

        // 前回接続状態を更新
        _previousConnectedIds.Clear();
        _previousConnectedIds.UnionWith(connectedIds);

        _connectionTrackingInitialized = true;
    }

    // タスクトレイの表示対象を決定する
    private string? ResolveSelectedDeviceId()
    {
        BluetoothDeviceInfo? preferred = null;

        // 1. 新規接続デバイスを最優先
        if (_autoSelectDeviceId is not null)
        {
            preferred = _devices.FirstOrDefault(d =>
                d.Id == _autoSelectDeviceId &&
                d.IsConnected &&
                d.BatteryPercent.HasValue);

            _autoSelectDeviceId = null;
        }

        // 2. 現在の選択デバイスが有効なら維持
        preferred ??= _devices.FirstOrDefault(d =>
            d.Id == _settings.SelectedDeviceId &&
            d.IsConnected &&
            d.BatteryPercent.HasValue);

        // 3. 接続順序の新しいデバイスから検索
        if (preferred is null)
        {
            for (int i = _connectionOrder.Count - 1; i >= 0; i--)
            {
                string id = _connectionOrder[i];

                preferred = _devices.FirstOrDefault(d =>
                    d.Id == id &&
                    d.IsConnected &&
                    d.BatteryPercent.HasValue);

                if (preferred is not null)
                    break;
            }
        }

        // 4. 有効なデバイスが存在しない場合
        if (preferred is null)
            return null;

        // 5. 選択デバイスが変わった場合のみ設定保存
        if (_settings.SelectedDeviceId != preferred.Id)
        {
            _settings.SelectedDeviceId = preferred.Id;
            _settingsService.Save(_settings);
        }

        return preferred.Id;
    }

    private void RebuildTrayDeviceMenu(string? selectedId)
    {
        _deviceMenu.DropDownItems.Clear();
        if (_devices.Count == 0)
        {
            _deviceMenu.DropDownItems.Add("対象デバイスなし").Enabled = false;
            return;
        }
        foreach (BluetoothDeviceInfo device in _devices)
        {
            var item = new ToolStripMenuItem($"{device.Name}  {device.BatteryText}")
            {
                Checked = device.Id == selectedId,
                Tag = device.Id
            };
            item.Click += (_, _) => SelectDevice((string)item.Tag!);
            _deviceMenu.DropDownItems.Add(item);
        }
    }

    private void SelectDevice(string id)
    {
        _settings.SelectedDeviceId = id;
        _settingsService.Save(_settings);
        BluetoothDeviceInfo? selected = _devices.FirstOrDefault(d => d.Id == id);
        UpdateTrayIcon(selected);
        foreach (ToolStripMenuItem item in _deviceMenu.DropDownItems.OfType<ToolStripMenuItem>())
            item.Checked = Equals(item.Tag, id);
        if (_deviceCombo.SelectedItem is not BluetoothDeviceInfo current || current.Id != id)
        {
            _suppressSelection = true;
            _deviceCombo.SelectedItem = selected;
            _suppressSelection = false;
        }
    }

    private void UpdateTrayIcon(BluetoothDeviceInfo? selected)
    {
        Icon replacement = TrayIconRenderer.Create(selected?.BatteryPercent, selected?.IsConnected == true);
        _notifyIcon.Icon = replacement;
        _currentIcon?.Dispose();
        _currentIcon = replacement;

        // 更新失敗時、または対象デバイスが存在しない場合
        if (selected is null)
        {
            _notifyIcon.Text = "Bluetooth Battery Monitor - 対象なし";
            return;
        }

        // 接続中でバッテリー残量を取得できているデバイス
        var batteryDevices = _devices
            .Where(d => d.IsConnected && d.BatteryPercent.HasValue)
            .OrderByDescending(d => d.Id == selected.Id)
            .ThenBy(d => d.Name);

        // デバイスごとに改行して表示
        string tooltip = string.Join("\n",
            batteryDevices.Select(d => $"{d.Name}: {d.BatteryText}"));

        if (string.IsNullOrEmpty(tooltip))
            tooltip = $"{selected.Name}: {selected.BatteryText}";

        // ツールチップの文字数制限
        _notifyIcon.Text = tooltip.Length <= 63
            ? tooltip
            : tooltip[..63];
    }
    
    private void CheckLowBatteryNotifications()
    {
        bool changed = false;
        foreach (BluetoothDeviceInfo device in _devices)
        {
            bool isLow = device.IsConnected && device.BatteryPercent is <= 20;
            if (isLow && _settings.LowBatteryNotifiedIds.Add(device.Id))
            {
                _notifyIcon.ShowBalloonTip(5000, "バッテリー残量が少なくなっています",
                    $"{device.Name}: {device.BatteryPercent}%", ToolTipIcon.Warning);
                changed = true;
            }
            else if (!isLow && _settings.LowBatteryNotifiedIds.Remove(device.Id))
            {
                changed = true;
            }
        }
        if (changed) _settingsService.Save(_settings);
    }

    private void ChangeStartup(bool enabled)
    {
        try
        {
            StartupService.SetEnabled(enabled);
            _settings.StartWithWindows = enabled;
            _settingsService.Save(_settings);
            _startupCheckBox.Checked = enabled;
            _startupMenu.Checked = enabled;
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            MessageBox.Show($"自動実行設定を変更できませんでした。\n{ex.Message}", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _startupCheckBox.Checked = _settings.StartWithWindows;
            _startupMenu.Checked = _settings.StartWithWindows;
        }
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        _timer.Stop();
        _notifyIcon.Visible = false;
        Close();
    }

    private void ShowSettings()
    {
        using var form = new SettingsForm(_settings);

        if (form.ShowDialog(this) != DialogResult.OK)
            return;

        _settings.MeasurementIntervalSeconds =
            form.MeasurementIntervalSeconds;

        _settings.HistoryIntervalSeconds =
            form.HistoryIntervalSeconds;

        _settings.HistoryRetentionDays =
            form.HistoryRetentionDays;

        _settings.MinimumEstimateMinutes =
            form.MinimumEstimateMinutes;

        // 測定間隔を即時反映
        _timer.Interval =
            _settings.MeasurementIntervalSeconds * 1000;

        // 設定保存
        _settingsService.Save(_settings);

        // 履歴保存期間を即時反映
        try
        {
            _historyService.Cleanup(
                _settings.HistoryRetentionDays);
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
        }

        _statusLabel.Text =
            $"設定変更完了／測定間隔：{_settings.MeasurementIntervalSeconds}秒";
    }

    private void UpdateEstimates()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        IReadOnlyList<BatteryHistoryRecord> history = _historyService.Load(now.AddHours(-24), now);
        TimeSpan maximumGap = TimeSpan.FromSeconds(Math.Max(
            _settings.HistoryIntervalSeconds * 2.5,
            _settings.MeasurementIntervalSeconds * 3));

        _estimates = _devices.ToDictionary(
            device => device.Id,
            device => _estimateService.Calculate(
                device,
                history,
                _settings.MinimumEstimateMinutes,
                maximumGap,
                now),
            StringComparer.OrdinalIgnoreCase);
    }

    private void ShowGraph()
    {
        using var form = new GraphForm(_historyService, _devices);
        form.ShowDialog(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _refreshLock.Dispose();
            _notifyIcon.Dispose();
            _trayMenu.Dispose();
            _currentIcon?.Dispose();
        }
        base.Dispose(disposing);
    }
}
