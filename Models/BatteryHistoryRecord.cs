namespace BluetoothBatteryMonitor.Models;

internal sealed record BatteryHistoryRecord(
    DateTimeOffset Timestamp,
    string DeviceId,
    string DeviceName,
    bool IsConnected,
    int? BatteryPercent);
