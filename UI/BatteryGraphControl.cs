using BluetoothBatteryMonitor.Models;
using System.ComponentModel;

namespace BluetoothBatteryMonitor.UI;

internal sealed class BatteryGraphControl : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlyList<BatteryGraphSeries> Series { get; set; } = Array.Empty<BatteryGraphSeries>();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DateTimeOffset From { get; set; } = DateTimeOffset.Now.AddHours(-24);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DateTimeOffset To { get; set; } = DateTimeOffset.Now;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal TimeSpan GapThreshold { get; set; } = TimeSpan.FromMinutes(10);

    internal BatteryGraphControl()
    {
        DoubleBuffered = true;
        BackColor = Color.White;
        Dock = DockStyle.Fill;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        BatteryGraphRenderer.Draw(e.Graphics, ClientRectangle, Series, From, To, GapThreshold);

        if (Series.Count == 0 || Series.All(s => s.Records.All(r => !r.IsConnected || r.BatteryPercent is null)))
        {
            using var brush = new SolidBrush(Color.DimGray);
            using var font = new Font("Segoe UI", 11f);
            const string message = "選択期間に表示できる履歴がありません。";
            SizeF size = e.Graphics.MeasureString(message, font);
            e.Graphics.DrawString(message, font, brush,
                (ClientSize.Width - size.Width) / 2,
                (ClientSize.Height - size.Height) / 2);
        }
    }
}
