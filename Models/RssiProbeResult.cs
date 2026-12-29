namespace BluetoothBatteryMonitor.Models;

internal sealed record RssiProbeResult(
    string DeviceName,
    string InstanceId,
    int SignalStrength,
    bool IsConnected);
