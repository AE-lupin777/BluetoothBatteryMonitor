using System.Text.Json;
using BluetoothBatteryMonitor.Models;

namespace BluetoothBatteryMonitor.Services;

internal sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _directory;
    private string SettingsPath => Path.Combine(_directory, "settings.json");

    internal SettingsService(string? dataDirectory = null)
    {
        _directory = dataDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BluetoothBatteryMonitor");
    }

    internal AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            return new AppSettings();
        }
    }

    internal void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            string tempPath = SettingsPath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tempPath, SettingsPath, true);
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
        }
    }
}
