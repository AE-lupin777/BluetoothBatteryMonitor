using System.Text.Json;
using BluetoothBatteryMonitor.Services;
using BluetoothBatteryMonitor.UI;

namespace BluetoothBatteryMonitor;

internal static class Program
{
    private const string MutexName = "Local\\BluetoothBatteryMonitor.SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        string? diagnosticPath = GetDiagnosticPath(args);
        if (diagnosticPath is not null)
        {
            RunDiagnostics(diagnosticPath);
            return;
        }

        string? dataDirectory = GetArgumentValue(args, "--data-dir=");
        if (dataDirectory is not null) AppLog.Configure(dataDirectory);

        using var mutex = new Mutex(true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show("Bluetooth Battery Monitor は既に起動しています。", "Bluetooth Battery Monitor",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => AppLog.Write(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppLog.Write(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Write(e.Exception);
            e.SetObserved();
        };

        bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        Application.Run(new MainForm(startMinimized, dataDirectory));
        GC.KeepAlive(mutex);
    }

    private static string? GetDiagnosticPath(IEnumerable<string> args)
    {
        const string prefix = "--diagnose=";
        string? argument = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return argument is null ? null : argument[prefix.Length..].Trim('"');
    }

    private static string? GetArgumentValue(IEnumerable<string> args, string prefix)
    {
        string? argument = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return argument is null ? null : Path.GetFullPath(argument[prefix.Length..].Trim('"'));
    }

    private static void RunDiagnostics(string path)
    {
        try
        {
            var service = new BluetoothBatteryService();
            var result = service.GetDevices();
            var rssiProperties = service.ProbeRssiProperties();
            string json = JsonSerializer.Serialize(new
            {
                ExecutedAt = DateTimeOffset.Now,
                OS = Environment.OSVersion.VersionString,
                Devices = result,
                RssiProperties = rssiProperties
            }, new JsonSerializerOptions { WriteIndented = true });
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new { Error = ex.ToString() },
                new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
