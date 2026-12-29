using BluetoothBatteryMonitor.Models;

namespace BluetoothBatteryMonitor.UI;

internal static class BatteryGraphRenderer
{
    internal static void Draw(
        Graphics graphics,
        Rectangle bounds,
        IReadOnlyList<BatteryGraphSeries> series,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeSpan gapThreshold)
    {
        graphics.Clear(Color.White);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        var plot = new Rectangle(bounds.Left + 58, bounds.Top + 18,
            Math.Max(10, bounds.Width - 78), Math.Max(10, bounds.Height - 64));
        using var gridPen = new Pen(Color.Gainsboro);
        using var axisPen = new Pen(Color.DimGray);
        using var labelBrush = new SolidBrush(Color.DimGray);
        using var labelFont = new Font("Segoe UI", 8.5f);

        for (int value = 0; value <= 100; value += 20)
        {
            int y = plot.Bottom - (int)Math.Round(plot.Height * value / 100d);
            graphics.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            string label = $"{value}%";
            SizeF size = graphics.MeasureString(label, labelFont);
            graphics.DrawString(label, labelFont, labelBrush, plot.Left - size.Width - 6, y - size.Height / 2);
        }

        graphics.DrawRectangle(axisPen, plot);
        TimeSpan range = to - from;
        if (range <= TimeSpan.Zero) return;

        for (int i = 0; i <= 4; i++)
        {
            DateTimeOffset time = from + TimeSpan.FromTicks(range.Ticks * i / 4);
            int x = plot.Left + plot.Width * i / 4;
            string label = range.TotalDays >= 2
                ? time.LocalDateTime.ToString("MM/dd HH:mm")
                : time.LocalDateTime.ToString("HH:mm");
            SizeF size = graphics.MeasureString(label, labelFont);
            float labelX = Math.Clamp(x - size.Width / 2, bounds.Left, bounds.Right - size.Width);
            graphics.DrawString(label, labelFont, labelBrush, labelX, plot.Bottom + 7);
        }

        foreach (BatteryGraphSeries item in series)
        {
            using var linePen = new Pen(item.Color, 2f);
            BatteryHistoryRecord? previous = null;
            foreach (BatteryHistoryRecord record in item.Records.OrderBy(r => r.Timestamp))
            {
                if (!record.IsConnected || record.BatteryPercent is not int battery || battery is < 0 or > 100)
                {
                    previous = null;
                    continue;
                }

                if (previous is not null &&
                    record.Timestamp - previous.Timestamp <= gapThreshold &&
                    previous.BatteryPercent is int previousBattery)
                {
                    graphics.DrawLine(linePen,
                        MapX(previous.Timestamp, from, range, plot),
                        MapY(previousBattery, plot),
                        MapX(record.Timestamp, from, range, plot),
                        MapY(battery, plot));
                }

                float x = MapX(record.Timestamp, from, range, plot);
                float y = MapY(battery, plot);
                using var dotBrush = new SolidBrush(item.Color);
                graphics.FillEllipse(dotBrush, x - 2.5f, y - 2.5f, 5f, 5f);
                previous = record;
            }
        }
    }

    private static float MapX(DateTimeOffset value, DateTimeOffset from, TimeSpan range, Rectangle plot) =>
        plot.Left + (float)((value - from).TotalSeconds / range.TotalSeconds * plot.Width);

    private static float MapY(int battery, Rectangle plot) =>
        plot.Bottom - (float)(battery / 100d * plot.Height);
}
