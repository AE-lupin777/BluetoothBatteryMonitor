namespace BluetoothBatteryMonitor.Models;

internal sealed record BatteryEstimate(
    double? ConsumptionRatePerHour,
    TimeSpan? RemainingTime,
    TimeSpan MeasuredDuration,
    bool IsAvailable)
{
    internal static BatteryEstimate Measuring(TimeSpan measuredDuration) =>
        new(null, null, measuredDuration, true);

    internal static BatteryEstimate Unavailable =>
        new(null, null, TimeSpan.Zero, false);

    internal string ConsumptionRateText => !IsAvailable
        ? "―"
        : ConsumptionRatePerHour is double rate
            ? $"{rate:F1}%/h"
            : "計測中";

    internal string RemainingTimeText => !IsAvailable
        ? "―"
        : RemainingTime is TimeSpan remaining
            ? FormatRemainingTime(remaining)
            : "計測中";

    private static string FormatRemainingTime(TimeSpan value)
    {
        if (value <= TimeSpan.Zero) return "約0時間";
        if (value.TotalHours >= 1000) return "1000時間以上";
        if (value.TotalHours >= 10) return $"約{Math.Round(value.TotalHours):0}時間";
        if (value.TotalHours >= 1)
        {
            int hours = (int)value.TotalHours;
            int minutes = (int)Math.Round((value.TotalHours - hours) * 60 / 10) * 10;
            if (minutes >= 60) { hours++; minutes = 0; }
            return minutes == 0 ? $"約{hours}時間" : $"約{hours}時間{minutes}分";
        }

        int totalMinutes = Math.Max(1, (int)Math.Round(value.TotalMinutes / 5) * 5);
        return $"約{totalMinutes}分";
    }
}
