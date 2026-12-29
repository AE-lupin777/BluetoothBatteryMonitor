namespace BluetoothBatteryMonitor.Models;

internal sealed record BluetoothDeviceInfo(
    string Id,
    string Name,
    bool IsConnected,
    int? BatteryPercent,
    DateTimeOffset UpdatedAt)
{
    public string StatusText => IsConnected ? "接続中" : "未接続";
    public string BatteryText => IsConnected && BatteryPercent is int value ? $"{value}%" : "取得不可";
    public override string ToString() => $"{Name}  ({BatteryText})";
}
