namespace BluetoothBatteryMonitor.Services;

internal static class AppLog
{
    private static readonly object Sync = new();
    private static string _directoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BluetoothBatteryMonitor");
    internal static string FilePath => Path.Combine(_directoryPath, "app.log");

    internal static void Configure(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) return;
        _directoryPath = Path.GetFullPath(dataDirectory);
    }

    internal static void Write(Exception exception) => Write(exception.ToString());

    internal static void Write(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(_directoryPath);
                File.AppendAllText(FilePath, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging failures must not stop the tray application.
        }
    }
}
