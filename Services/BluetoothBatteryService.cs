using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using BluetoothBatteryMonitor.Models;

namespace BluetoothBatteryMonitor.Services;

internal sealed class BluetoothBatteryService
{
    private const uint DigcfAllClasses = 0x00000004;
    private const uint DnStarted = 0x00000008;
    private const uint DnDeviceDisconnected = 0x02000000;
    private const int ErrorNoMoreItems = 259;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    private static readonly DevPropKey KeyFriendlyName = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
    private static readonly DevPropKey KeyDeviceDescription = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 2);
    private static readonly DevPropKey KeyContainerId = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 18);
    private static readonly DevPropKey KeyContainerConnected = new("78C34FC8-104A-4ACA-9EA4-524D52996E57", 55);
    private static readonly DevPropKey KeyBatteryLevel = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
    private static readonly DevPropKey KeyAepSignalStrength = new("A35996AB-11CF-4935-8B61-A6761081ECDF", 6);

    private static readonly string[] ProfileSuffixes =
    [
        " Hands-Free AG", " Hands-Free HF", " Hands-Free", " Handsfree AG", " Handsfree",
        " Avrcp Transport", " AVRCP Transport", " Avrcp トランスポート", " AVRCP トランスポート",
        " Hands-Free HF Audio", " Hands-Free AG Audio", " A2DP SNK", " Stereo", " Audio Sink", " Headset"
    ];

    internal IReadOnlyList<BluetoothDeviceInfo> GetDevices()
    {
        IntPtr deviceSet = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, DigcfAllClasses);
        if (deviceSet == InvalidHandleValue)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Bluetoothデバイスの列挙を開始できませんでした。");

        try
        {
            var found = new Dictionary<string, DeviceAccumulator>(StringComparer.OrdinalIgnoreCase);
            for (uint index = 0; ; index++)
            {
                var data = new SpDevInfoData { CbSize = (uint)Marshal.SizeOf<SpDevInfoData>() };
                if (!SetupDiEnumDeviceInfo(deviceSet, index, ref data))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == ErrorNoMoreItems) break;
                    continue;
                }

                string? instanceId = GetInstanceId(deviceSet, ref data);
                if (!IsBluetoothInstance(instanceId)) continue;

                string name = CleanName(GetString(deviceSet, ref data, KeyFriendlyName)
                    ?? GetString(deviceSet, ref data, KeyDeviceDescription)
                    ?? "Bluetooth デバイス");
                int? battery = GetBatteryPercent(deviceSet, ref data);
                bool isPhysicalNode = IsPhysicalBluetoothNode(instanceId!);
                if (!battery.HasValue && !isPhysicalNode) continue;

                Guid? containerId = GetGuid(deviceSet, ref data, KeyContainerId);
                string id = containerId is Guid guid && guid != Guid.Empty
                    ? guid.ToString("D")
                    : CreateFallbackId(name);

                bool? propertyConnected = GetBoolean(deviceSet, ref data, KeyContainerConnected);
                bool statusConnected = IsDevNodeConnected(data.DevInst);

                if (!found.TryGetValue(id, out DeviceAccumulator? accumulator))
                {
                    accumulator = new DeviceAccumulator(id, name);
                    found.Add(id, accumulator);
                }

                bool connectionIsAuthoritative = propertyConnected.HasValue || isPhysicalNode;
                accumulator.Merge(name, propertyConnected ?? statusConnected, connectionIsAuthoritative, battery);
            }

            DateTimeOffset now = DateTimeOffset.Now;
            return found.Values
                .Where(d => d.BatteryPercent.HasValue || !IsGenericName(d.Name))
                .Select(d => new BluetoothDeviceInfo(d.Id, d.Name, d.IsConnected, d.BatteryPercent, now))
                .OrderByDescending(d => d.IsConnected)
                .ThenByDescending(d => d.BatteryPercent.HasValue)
                .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(deviceSet);
        }
    }

    internal IReadOnlyList<RssiProbeResult> ProbeRssiProperties()
    {
        IntPtr deviceSet = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, DigcfAllClasses);
        if (deviceSet == InvalidHandleValue)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "RSSIプロパティの列挙を開始できませんでした。");

        try
        {
            var results = new List<RssiProbeResult>();
            for (uint index = 0; ; index++)
            {
                var data = new SpDevInfoData { CbSize = (uint)Marshal.SizeOf<SpDevInfoData>() };
                if (!SetupDiEnumDeviceInfo(deviceSet, index, ref data))
                {
                    if (Marshal.GetLastWin32Error() == ErrorNoMoreItems) break;
                    continue;
                }

                string? instanceId = GetInstanceId(deviceSet, ref data);
                if (!IsBluetoothInstance(instanceId)) continue;

                int? rssi = GetInt32(deviceSet, ref data, KeyAepSignalStrength);
                if (rssi is null || rssi is < -127 or > 20) continue;

                string name = CleanName(GetString(deviceSet, ref data, KeyFriendlyName)
                    ?? GetString(deviceSet, ref data, KeyDeviceDescription)
                    ?? "Bluetooth デバイス");
                bool connected = GetBoolean(deviceSet, ref data, KeyContainerConnected)
                    ?? IsDevNodeConnected(data.DevInst);

                results.Add(new RssiProbeResult(name, instanceId!, rssi.Value, connected));
            }

            return results
                .DistinctBy(r => (r.DeviceName, r.InstanceId))
                .OrderBy(r => r.DeviceName, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(deviceSet);
        }
    }

    private static bool IsBluetoothInstance(string? instanceId) =>
        !string.IsNullOrWhiteSpace(instanceId) &&
        (instanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
         || instanceId.Contains("\\BTH", StringComparison.OrdinalIgnoreCase));

    private static bool IsPhysicalBluetoothNode(string instanceId) =>
        instanceId.StartsWith("BTHENUM\\DEV_", StringComparison.OrdinalIgnoreCase)
        || instanceId.StartsWith("BTHLEDEVICE\\", StringComparison.OrdinalIgnoreCase)
        || instanceId.StartsWith("BTHLE\\DEV_", StringComparison.OrdinalIgnoreCase);

    private static string CreateFallbackId(string name) => $"name:{name.ToLowerInvariant()}";

    private static bool IsGenericName(string name) =>
        name.Equals("Bluetooth デバイス", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Bluetooth Device", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Microsoft Bluetooth Enumerator", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Bluetooth Adapter", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Bluetooth アダプター", StringComparison.OrdinalIgnoreCase);

    private static string CleanName(string name)
    {
        string result = name.Trim();
        foreach (string suffix in ProfileSuffixes)
        {
            if (result.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                result = result[..^suffix.Length].Trim();
                break;
            }
        }
        return string.IsNullOrWhiteSpace(result) ? "Bluetooth デバイス" : result;
    }

    private static bool IsDevNodeConnected(uint devInst)
    {
        uint result = CM_Get_DevNode_Status(out uint status, out _, devInst, 0);
        return result == 0 && (status & DnStarted) != 0 && (status & DnDeviceDisconnected) == 0;
    }

    private static int? GetBatteryPercent(IntPtr set, ref SpDevInfoData data)
    {
        byte[]? bytes = GetProperty(set, ref data, KeyBatteryLevel);
        if (bytes is null || bytes.Length == 0) return null;
        int value = bytes.Length >= 4 ? BitConverter.ToInt32(bytes, 0) : bytes[0];
        return value is >= 0 and <= 100 ? value : null;
    }

    private static string? GetString(IntPtr set, ref SpDevInfoData data, DevPropKey key)
    {
        byte[]? bytes = GetProperty(set, ref data, key);
        return bytes is null ? null : Encoding.Unicode.GetString(bytes).TrimEnd('\0').Trim();
    }

    private static Guid? GetGuid(IntPtr set, ref SpDevInfoData data, DevPropKey key)
    {
        byte[]? bytes = GetProperty(set, ref data, key);
        return bytes is { Length: >= 16 } ? new Guid(bytes.AsSpan(0, 16)) : null;
    }

    private static bool? GetBoolean(IntPtr set, ref SpDevInfoData data, DevPropKey key)
    {
        byte[]? bytes = GetProperty(set, ref data, key);
        return bytes is { Length: > 0 } ? bytes[0] != 0 : null;
    }

    private static int? GetInt32(IntPtr set, ref SpDevInfoData data, DevPropKey key)
    {
        byte[]? bytes = GetProperty(set, ref data, key);
        return bytes is { Length: >= 4 } ? BitConverter.ToInt32(bytes, 0) : null;
    }

    private static byte[]? GetProperty(IntPtr set, ref SpDevInfoData data, DevPropKey key)
    {
        uint required = 0;
        _ = SetupDiGetDeviceProperty(set, ref data, ref key, out _, null, 0, out required, 0);
        if (required == 0) return null;
        var buffer = new byte[required];
        return SetupDiGetDeviceProperty(set, ref data, ref key, out _, buffer, required, out _, 0)
            ? buffer
            : null;
    }

    private static string? GetInstanceId(IntPtr set, ref SpDevInfoData data)
    {
        var buffer = new StringBuilder(1024);
        return SetupDiGetDeviceInstanceId(set, ref data, buffer, buffer.Capacity, out _)
            ? buffer.ToString()
            : null;
    }

    private sealed class DeviceAccumulator(string id, string name)
    {
        internal string Id { get; } = id;
        internal string Name { get; private set; } = name;
        internal bool IsConnected { get; private set; }
        internal int? BatteryPercent { get; private set; }
        private bool HasAuthoritativeConnection { get; set; }

        internal void Merge(string name, bool connected, bool connectionIsAuthoritative, int? battery)
        {
            if (Name.Length < name.Length && !IsGenericName(name)) Name = name;
            if (connectionIsAuthoritative)
            {
                IsConnected = HasAuthoritativeConnection ? IsConnected || connected : connected;
                HasAuthoritativeConnection = true;
            }
            else if (!HasAuthoritativeConnection)
            {
                IsConnected |= connected;
            }
            if (battery.HasValue) BatteryPercent = battery;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevInfoData
    {
        internal uint CbSize;
        internal Guid ClassGuid;
        internal uint DevInst;
        internal IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        internal Guid FormatId;
        internal uint PropertyId;
        internal DevPropKey(string guid, uint propertyId)
        {
            FormatId = new Guid(guid);
            PropertyId = propertyId;
        }
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SpDevInfoData deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInstanceId(IntPtr deviceInfoSet, ref SpDevInfoData deviceInfoData,
        StringBuilder deviceInstanceId, int deviceInstanceIdSize, out int requiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceProperty(IntPtr deviceInfoSet, ref SpDevInfoData deviceInfoData,
        ref DevPropKey propertyKey, out uint propertyType, byte[]? propertyBuffer, uint propertyBufferSize,
        out uint requiredSize, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problemNumber, uint devInst, uint flags);
}
