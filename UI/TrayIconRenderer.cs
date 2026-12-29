using System.Runtime.InteropServices;

namespace BluetoothBatteryMonitor.UI;

internal static class TrayIconRenderer
{
    internal static Icon Create(int? batteryPercent, bool connected)
    {
        Color color = GetColor(batteryPercent, connected);
        using var bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var background = new SolidBrush(color);
            using var outline = new Pen(Color.FromArgb(220, 255, 255, 255), 1.5f);
            graphics.FillEllipse(background, 1, 1, 29, 29);
            graphics.DrawEllipse(outline, 1, 1, 29, 29);

            string text = connected && batteryPercent is int value ? value.ToString() : "—";
            float fontSize = text.Length >= 3 ? 10f : 12f;
            using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.White);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            graphics.DrawString(text, font, textBrush, new RectangleF(0, 0, 31, 31), format);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using Icon temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static Color GetColor(int? value, bool connected)
    {
        if (!connected || value is null) return Color.Gray;
        if (value <= 20) return Color.FromArgb(211, 47, 47);
        if (value <= 50) return Color.FromArgb(245, 166, 35);
        return Color.FromArgb(46, 125, 50);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
