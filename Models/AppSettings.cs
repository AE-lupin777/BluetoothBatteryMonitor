namespace BluetoothBatteryMonitor.Models;

internal sealed class AppSettings
{
    public string? SelectedDeviceId { get; set; }
    public bool StartWithWindows { get; set; }

    public HashSet<string> LowBatteryNotifiedIds { get; set; }
        = new(StringComparer.OrdinalIgnoreCase);

    // 測定間隔（秒）
    public int MeasurementIntervalSeconds { get; set; } = 30;

    // 履歴記録間隔（秒）
    public int HistoryIntervalSeconds { get; set; } = 60;

    // 履歴保存期間（日）
    public int HistoryRetentionDays { get; set; } = 30;

    // 消費速度を算出するための最低計測時間（分）
    public int MinimumEstimateMinutes { get; set; } = 10;
}
