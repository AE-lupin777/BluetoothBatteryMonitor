# Windows x64向けビルド

Windows 11、.NET 10 SDK（確認環境は10.0.405）、PowerShellを使用します。初回の依存関係の復元には nuget.org への接続が必要です。展開したフォルダの直下で以下を実行します。

```powershell
dotnet --list-sdks
.\Build.ps1
Get-Content .\Tests\TestResults\latest-summary.txt
```

既定はReleaseです。テストは独立したコンソールアプリで、成功時は Passed=11、Failed=0 です。テスト結果にはローカルパスが含まれるため共有時は注意してください。生成先は `publish\BluetoothBatteryMonitor.exe` です。実行先への.NETの導入は不要です。

SDKの場所を指定する場合は `-DotNetPath` を使います。テストを省く場合のみ `-SkipTests` を指定します。
