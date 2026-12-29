using BluetoothBatteryMonitor.Models;
using BluetoothBatteryMonitor.Services;
using BluetoothBatteryMonitor.UI;

namespace BluetoothBatteryMonitor.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main()
    {
        string resultsRoot = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "TestResults");
        resultsRoot = Path.GetFullPath(resultsRoot);
        Directory.CreateDirectory(resultsRoot);
        string runDirectory = Path.Combine(resultsRoot, $"run-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(runDirectory);

        Run("CSV互換読込", () => TestCsvLoad(runDirectory));
        Run("消費速度と残り時間", TestEstimate);
        Run("残量変化なし", TestNoChange);
        Run("切断中", TestDisconnected);
        Run("充電後の区間リセット", TestChargeReset);
        Run("長い欠損期間の除外", TestGapReset);
        Run("異常CSVの除外", TestInvalidCsv);
        Run("設定保存と復元", () => TestSettings(runDirectory));
        Run("履歴保存期間の削除", () => TestCleanup(runDirectory));
        Run("CSV閲覧アクセス", () => TestHistoryAccess(runDirectory));
        Run("グラフ描画", () => TestGraph(runDirectory));

        string summary = $"Passed={_passed}{Environment.NewLine}Failed={_failed}{Environment.NewLine}" +
                         $"ExecutedAt={DateTimeOffset.Now:O}{Environment.NewLine}" +
                         $"RunDirectory={runDirectory}{Environment.NewLine}";
        File.WriteAllText(Path.Combine(resultsRoot, "latest-summary.txt"), summary);
        Console.WriteLine(summary);
        return _failed == 0 ? 0 : 1;
    }

    private static void TestCsvLoad(string runDirectory)
    {
        string history = Path.Combine(runDirectory, "history-load");
        Directory.CreateDirectory(history);
        File.WriteAllText(Path.Combine(history, "20261213.csv"),
            "Timestamp,DeviceId,DeviceName,IsConnected,BatteryPercent\r\n" +
            "2026/12/13 12:00:00,\"name:sample\",\"Sample\",1,100\r\n" +
            "2026/12/13 12:01:00,\"name:sample\",\"Sample\",0,\r\n");

        var service = new BatteryHistoryService(history);
        var records = service.Load(
            new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.FromHours(9)),
            new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.FromHours(9)));
        Equal(2, records.Count);
        Equal(100, records[0].BatteryPercent);
        True(!records[1].IsConnected && records[1].BatteryPercent is null);
    }

    private static void TestEstimate()
    {
        DateTimeOffset now = new(2026, 12, 13, 20, 0, 0, TimeSpan.FromHours(9));
        BluetoothDeviceInfo device = Device(80, true, now);
        var history = new[] { Record(now.AddHours(-5), 100), Record(now.AddHours(-2), 88) };
        BatteryEstimate result = Service().Calculate(device, history, 10, TimeSpan.FromHours(6), now);
        Near(4.0, result.ConsumptionRatePerHour!.Value, 0.01);
        Near(20.0, result.RemainingTime!.Value.TotalHours, 0.01);
    }

    private static void TestNoChange()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        BatteryEstimate result = Service().Calculate(Device(80, true, now),
            new[] { Record(now.AddHours(-1), 80) }, 10, TimeSpan.FromHours(2), now);
        True(result.IsAvailable && result.ConsumptionRatePerHour is null);
    }

    private static void TestDisconnected()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        BatteryEstimate result = Service().Calculate(Device(null, false, now),
            new[] { Record(now.AddHours(-1), 90) }, 10, TimeSpan.FromHours(2), now);
        True(!result.IsAvailable);
    }

    private static void TestChargeReset()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        var history = new[]
        {
            Record(now.AddHours(-2), 80),
            Record(now.AddHours(-1), 70),
            Record(now.AddMinutes(-30), 90)
        };
        BatteryEstimate result = Service().Calculate(Device(85, true, now), history, 10, TimeSpan.FromHours(2), now);
        Near(10.0, result.ConsumptionRatePerHour!.Value, 0.01);
        Near(8.5, result.RemainingTime!.Value.TotalHours, 0.01);
    }

    private static void TestGapReset()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        var history = new[] { Record(now.AddHours(-5), 100), Record(now.AddHours(-4), 90) };
        BatteryEstimate result = Service().Calculate(Device(80, true, now), history, 10, TimeSpan.FromHours(2), now);
        True(result.ConsumptionRatePerHour is null);
    }

    private static void TestInvalidCsv()
    {
        True(!BatteryHistoryService.TryParseRecord("bad,line", out _));
        True(!BatteryHistoryService.TryParseRecord(
            "2026/12/13 10:00:00,\"id\",\"name\",1,101", out _));
    }

    private static void TestSettings(string runDirectory)
    {
        string settingsDir = Path.Combine(runDirectory, "settings");
        var service = new SettingsService(settingsDir);
        var expected = new AppSettings
        {
            MeasurementIntervalSeconds = 45,
            HistoryIntervalSeconds = 90,
            HistoryRetentionDays = 14,
            MinimumEstimateMinutes = 25,
            SelectedDeviceId = "test-device"
        };
        service.Save(expected);
        AppSettings actual = service.Load();
        Equal(45, actual.MeasurementIntervalSeconds);
        Equal(25, actual.MinimumEstimateMinutes);
        Equal("test-device", actual.SelectedDeviceId);
    }

    private static void TestCleanup(string runDirectory)
    {
        string history = Path.Combine(runDirectory, "history-cleanup");
        Directory.CreateDirectory(history);
        string old = Path.Combine(history, "20000101.csv");
        File.WriteAllText(old, "header");
        new BatteryHistoryService(history).Cleanup(30);
        True(!File.Exists(old));
    }

    private static void TestGraph(string runDirectory)
    {
        DateTimeOffset to = DateTimeOffset.Now;
        DateTimeOffset from = to.AddHours(-1);
        var series = new[]
        {
            new BatteryGraphSeries("test", "Test Device", Color.RoyalBlue,
            [Record(from, 100), Record(from.AddMinutes(30), 90), Record(to, 80)])
        };
        using var bitmap = new Bitmap(800, 420);
        using Graphics graphics = Graphics.FromImage(bitmap);
        BatteryGraphRenderer.Draw(graphics, new Rectangle(0, 0, 800, 420), series, from, to, TimeSpan.FromHours(1));
        string output = Path.Combine(runDirectory, "graph-test.png");
        bitmap.Save(output, System.Drawing.Imaging.ImageFormat.Png);
        True(new FileInfo(output).Length > 1000);
    }

    private static void TestHistoryAccess(string runDirectory)
    {
        string history = Path.Combine(runDirectory, "history-access");
        string preview = Path.Combine(runDirectory, "history-preview");
        Directory.CreateDirectory(history);

        DateTime localNow = new(2026, 12, 20, 12, 34, 56);
        string source = Path.Combine(history, "20261220.csv");
        const string content = "Timestamp,DeviceId,DeviceName,IsConnected,BatteryPercent\r\n" +
                               "2026/12/20 12:34:00,\"id\",\"name\",1,80\r\n";
        File.WriteAllText(source, content);

        var opened = new List<System.Diagnostics.ProcessStartInfo>();
        var historyService = new BatteryHistoryService(history);
        var access = new HistoryFileAccessService(historyService, opened.Add, preview);

        Equal(source, historyService.GetDailyFilePath(localNow));
        string openedPreview = access.OpenTodayCsv(localNow);
        access.OpenHistoryDirectory();

        Equal(2, opened.Count);
        True(opened[0].UseShellExecute && opened[1].UseShellExecute);
        Equal(openedPreview, opened[0].FileName);
        Equal(history, opened[1].FileName);
        True(openedPreview != source && File.Exists(openedPreview));
        Equal(content, File.ReadAllText(openedPreview));
        Equal(content, File.ReadAllText(source));

        Throws<FileNotFoundException>(() => access.OpenTodayCsv(localNow.AddDays(1)));

        var missingDirectoryAccess = new HistoryFileAccessService(
            new BatteryHistoryService(Path.Combine(runDirectory, "missing-history")),
            opened.Add,
            preview);
        Throws<DirectoryNotFoundException>(missingDirectoryAccess.OpenHistoryDirectory);

        var failingLauncher = new HistoryFileAccessService(
            historyService,
            _ => throw new InvalidOperationException("launch failed"),
            preview);
        Throws<InvalidOperationException>(() => failingLauncher.OpenTodayCsv(localNow));
    }

    private static BatteryEstimateService Service() => new();
    private static BluetoothDeviceInfo Device(int? battery, bool connected, DateTimeOffset time) =>
        new("test", "Test Device", connected, battery, time);
    private static BatteryHistoryRecord Record(DateTimeOffset time, int battery) =>
        new(time, "test", "Test Device", true, battery);

    private static void Run(string name, Action test)
    {
        try { test(); _passed++; Console.WriteLine($"PASS: {name}"); }
        catch (Exception ex) { _failed++; Console.WriteLine($"FAIL: {name}: {ex.Message}"); }
    }

    private static void True(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Condition was false.");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, actual {actual}.");
    }

    private static void Near(double expected, double actual, double tolerance)
    {
        if (Math.Abs(expected - actual) > tolerance)
            throw new InvalidOperationException($"Expected {expected}, actual {actual}.");
    }

    private static void Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
