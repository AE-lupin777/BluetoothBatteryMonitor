namespace BluetoothBatteryMonitor.Models;

internal sealed record BatteryGraphSeries(
    string DeviceId,
    string DeviceName,
    Color Color,
    IReadOnlyList<BatteryHistoryRecord> Records);
