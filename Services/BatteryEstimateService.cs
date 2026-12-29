using BluetoothBatteryMonitor.Models;

namespace BluetoothBatteryMonitor.Services;

internal sealed class BatteryEstimateService
{
    private static readonly TimeSpan HistoryWindow = TimeSpan.FromHours(24);

    internal BatteryEstimate Calculate(
        BluetoothDeviceInfo device,
        IEnumerable<BatteryHistoryRecord> history,
        int minimumMeasurementMinutes,
        TimeSpan maximumSampleGap,
        DateTimeOffset now)
    {
        if (!device.IsConnected || device.BatteryPercent is not int currentBattery)
            return BatteryEstimate.Unavailable;

        DateTimeOffset cutoff = now - HistoryWindow;
        var records = history
            .Where(r => r.DeviceId.Equals(device.Id, StringComparison.OrdinalIgnoreCase))
            .Where(r => r.Timestamp >= cutoff && r.Timestamp <= now)
            .OrderBy(r => r.Timestamp)
            .ToList();

        records.Add(new BatteryHistoryRecord(
            device.UpdatedAt,
            device.Id,
            device.Name,
            true,
            currentBattery));

        records = records
            .OrderBy(r => r.Timestamp)
            .GroupBy(r => r.Timestamp)
            .Select(g => g.Last())
            .ToList();

        var segment = new List<BatteryHistoryRecord>();
        BatteryHistoryRecord? previous = null;

        foreach (BatteryHistoryRecord record in records)
        {
            if (!record.IsConnected || record.BatteryPercent is not int battery || battery is < 0 or > 100)
            {
                segment.Clear();
                previous = null;
                continue;
            }

            bool reset = previous is not null &&
                ((record.Timestamp - previous.Timestamp) > maximumSampleGap ||
                 battery > previous.BatteryPercent);

            if (reset) segment.Clear();

            segment.Add(record);
            previous = record;
        }

        if (segment.Count < 2) return BatteryEstimate.Measuring(TimeSpan.Zero);

        BatteryHistoryRecord first = segment[0];
        BatteryHistoryRecord last = segment[^1];
        TimeSpan elapsed = last.Timestamp - first.Timestamp;
        TimeSpan minimum = TimeSpan.FromMinutes(Math.Clamp(minimumMeasurementMinutes, 1, 1440));

        if (elapsed < minimum) return BatteryEstimate.Measuring(elapsed);

        int decrease = first.BatteryPercent!.Value - last.BatteryPercent!.Value;
        if (decrease <= 0 || elapsed.TotalHours <= 0)
            return BatteryEstimate.Measuring(elapsed);

        double rate = decrease / elapsed.TotalHours;
        if (!double.IsFinite(rate) || rate <= 0 || rate > 100)
            return BatteryEstimate.Measuring(elapsed);

        double remainingHours = currentBattery / rate;
        if (!double.IsFinite(remainingHours) || remainingHours < 0 || remainingHours > 10000)
            return BatteryEstimate.Measuring(elapsed);

        return new BatteryEstimate(
            Math.Round(rate, 1, MidpointRounding.AwayFromZero),
            TimeSpan.FromHours(remainingHours),
            elapsed,
            true);
    }
}
