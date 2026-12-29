using System.Diagnostics;

namespace BluetoothBatteryMonitor.Services;

internal sealed class HistoryFileAccessService
{
    private readonly BatteryHistoryService _historyService;
    private readonly Action<ProcessStartInfo> _startProcess;
    private readonly string _previewDirectory;

    internal HistoryFileAccessService(
        BatteryHistoryService historyService,
        Action<ProcessStartInfo>? startProcess = null,
        string? previewDirectory = null)
    {
        _historyService = historyService;
        _startProcess = startProcess ?? (startInfo => Process.Start(startInfo));
        _previewDirectory = previewDirectory ?? Path.Combine(
            Path.GetTempPath(),
            "BluetoothBatteryMonitor",
            "CsvPreview");
    }

    internal string OpenTodayCsv(DateTime localNow)
    {
        string sourcePath = _historyService.GetDailyFilePath(localNow.Date);
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("本日分のCSV履歴ファイルがありません。", sourcePath);

        Directory.CreateDirectory(_previewDirectory);
        string previewPath = Path.Combine(
            _previewDirectory,
            $"{localNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.csv");

        using (var source = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete))
        using (var preview = new FileStream(
            previewPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read))
        {
            source.CopyTo(preview);
        }

        StartWithShell(previewPath);
        return previewPath;
    }

    internal void OpenHistoryDirectory()
    {
        string directory = _historyService.DirectoryPath;
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"CSV保存先フォルダがありません。\n{directory}");

        StartWithShell(directory);
    }

    private void StartWithShell(string path)
    {
        _startProcess(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }
}
