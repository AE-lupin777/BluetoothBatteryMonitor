using System.Globalization;
using System.Text;
using BluetoothBatteryMonitor.Models;

namespace BluetoothBatteryMonitor.Services;

internal sealed class BatteryHistoryService
{
    private readonly string _directory;

    private readonly Dictionary<string, BatteryHistoryRecord>
        _previousRecords = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, DateTimeOffset>
        _lastRecordedAt = new(StringComparer.OrdinalIgnoreCase);

    private DateTime _lastCleanupDate = DateTime.MinValue;

    internal BatteryHistoryService(string? historyDirectory = null)
    {
        _directory = historyDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BluetoothBatteryMonitor",
            "History");
    }

    internal string DirectoryPath => _directory;

    internal string GetDailyFilePath(DateTime localDate) =>
        Path.Combine(_directory, $"{localDate:yyyyMMdd}.csv");

    internal void Record(
        IReadOnlyList<BluetoothDeviceInfo> devices,
        AppSettings settings)
    {
        DateTimeOffset now = DateTimeOffset.Now;

        Directory.CreateDirectory(_directory);

        var records = new List<BatteryHistoryRecord>();

        var currentRecords =
            new Dictionary<string, BatteryHistoryRecord>(
                StringComparer.OrdinalIgnoreCase);

        foreach (var device in devices)
        {
            var record = new BatteryHistoryRecord(
                device.UpdatedAt,
                device.Id,
                device.Name,
                device.IsConnected,
                device.IsConnected
                    ? device.BatteryPercent
                    : null);

            currentRecords[device.Id] = record;
        }

        // 一覧から消えたデバイスも切断として扱う
        foreach (var previous in _previousRecords.Values)
        {
            if (previous.IsConnected &&
                !currentRecords.ContainsKey(previous.DeviceId))
            {
                currentRecords[previous.DeviceId] =
                    previous with
                    {
                        Timestamp = now,
                        IsConnected = false,
                        BatteryPercent = null
                    };
            }
        }

        foreach (var record in currentRecords.Values)
        {
            bool known = _previousRecords.TryGetValue(
                record.DeviceId, out var previous);

            bool connectionChanged =
                known &&
                previous!.IsConnected != record.IsConnected;

            bool intervalElapsed =
                !_lastRecordedAt.TryGetValue(
                    record.DeviceId, out var lastTime)
                ||
                (now - lastTime).TotalSeconds >=
                    settings.HistoryIntervalSeconds;

            // 接続中の定期記録、または接続状態変化
            if (connectionChanged ||
                (record.IsConnected && intervalElapsed))
            {
                records.Add(record);
            }
        }

        if (records.Count > 0)
        {
            WriteRecords(records, now);

            foreach (var record in records)
            {
                _lastRecordedAt[record.DeviceId] = now;
            }
        }

        _previousRecords.Clear();

        foreach (var pair in currentRecords)
        {
            _previousRecords[pair.Key] = pair.Value;
        }

        // 履歴削除は原則として1日1回
        if (_lastCleanupDate != now.LocalDateTime.Date)
        {
            Cleanup(settings.HistoryRetentionDays);
            _lastCleanupDate = now.LocalDateTime.Date;
        }
    }

    private void WriteRecords(
        IEnumerable<BatteryHistoryRecord> records,
        DateTimeOffset now)
    {
        string path = GetDailyFilePath(now.LocalDateTime.Date);

        bool writeHeader =
            !File.Exists(path) ||
            new FileInfo(path).Length == 0;

        using var writer = new StreamWriter(
            path,
            append: true,
            new UTF8Encoding(true));

        if (writeHeader)
        {
            writer.WriteLine(
                "Timestamp,DeviceId,DeviceName,IsConnected,BatteryPercent");
        }

        foreach (var record in records)
        {
            writer.WriteLine(string.Join(",",
                record.Timestamp.ToOffset(TimeSpan.FromHours(9)).ToString(
                    "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture),
                EscapeCsv(record.DeviceId),
                EscapeCsv(record.DeviceName),

                record.IsConnected ? "1" : "0",

                record.BatteryPercent?.ToString(
                    CultureInfo.InvariantCulture) ?? ""));
        }
    }

    internal void Cleanup(int retentionDays)
    {
        if (!Directory.Exists(_directory))
            return;

        DateTime cutoff = DateTime.Today.AddDays(
            -(Math.Max(1, retentionDays) - 1));

        foreach (string path in
            Directory.EnumerateFiles(_directory, "*.csv"))
        {
            string name =
                Path.GetFileNameWithoutExtension(path);

            if (DateTime.TryParseExact(
                name,
                "yyyyMMdd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime date)
                && date.Date < cutoff)
            {
                File.Delete(path);
            }
        }
    }

    internal IReadOnlyList<BatteryHistoryRecord> Load(
        DateTimeOffset from,
        DateTimeOffset to)
    {
        if (!Directory.Exists(_directory) || to < from)
            return Array.Empty<BatteryHistoryRecord>();

        var result = new List<BatteryHistoryRecord>();
        DateTime firstDate = from.ToOffset(TimeSpan.FromHours(9)).Date;
        DateTime lastDate = to.ToOffset(TimeSpan.FromHours(9)).Date;

        for (DateTime date = firstDate; date <= lastDate; date = date.AddDays(1))
        {
            string path = GetDailyFilePath(date);
            if (!File.Exists(path)) continue;

            try
            {
                foreach (string line in File.ReadLines(path).Skip(1))
                {
                    if (TryParseRecord(line, out BatteryHistoryRecord? record) &&
                        record.Timestamp >= from && record.Timestamp <= to)
                    {
                        result.Add(record);
                    }
                }
            }
            catch (IOException ex)
            {
                AppLog.Write(ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                AppLog.Write(ex);
            }
        }

        return result.OrderBy(r => r.Timestamp).ToArray();
    }

    internal static bool TryParseRecord(string line, out BatteryHistoryRecord record)
    {
        record = null!;
        IReadOnlyList<string> columns = ParseCsvLine(line);
        if (columns.Count != 5) return false;

        if (!DateTime.TryParseExact(
                columns[0],
                "yyyy/MM/dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime localTime))
            return false;

        if (string.IsNullOrWhiteSpace(columns[1]) ||
            string.IsNullOrWhiteSpace(columns[2]) ||
            (columns[3] != "0" && columns[3] != "1"))
            return false;

        int? battery = null;
        if (!string.IsNullOrWhiteSpace(columns[4]))
        {
            if (!int.TryParse(columns[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ||
                value is < 0 or > 100)
                return false;
            battery = value;
        }

        bool connected = columns[3] == "1";
        if (!connected) battery = null;

        record = new BatteryHistoryRecord(
            new DateTimeOffset(DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified), TimeSpan.FromHours(9)),
            columns[1],
            columns[2],
            connected,
            battery);
        return true;
    }

    private static IReadOnlyList<string> ParseCsvLine(string line)
    {
        var columns = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (c == ',' && !quoted)
            {
                columns.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        columns.Add(current.ToString());
        return quoted ? Array.Empty<string>() : columns;
    }

    private static string EscapeCsv(string value)
    {
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
