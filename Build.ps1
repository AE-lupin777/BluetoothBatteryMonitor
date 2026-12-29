[CmdletBinding()]
param(
    [string]$DotNetPath = "dotnet",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$projectRoot = $PSScriptRoot
$projectFile = Join-Path $projectRoot "BluetoothBatteryMonitor.csproj"
$publishDir = Join-Path $projectRoot "publish"
$nugetConfig = Join-Path $projectRoot "NuGet.Config"
$testProject = Join-Path $projectRoot "Tests\BluetoothBatteryMonitor.Tests.csproj"
$env:NUGET_PACKAGES = Join-Path $projectRoot ".packages"
$env:NUGET_HTTP_CACHE_PATH = Join-Path $projectRoot ".nuget-http-cache"
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $projectRoot ".nuget-plugin-cache"

Write-Host "Building Bluetooth Battery Monitor (.NET 10 / $Configuration)..."
& $DotNetPath restore $projectFile --configfile $nugetConfig --runtime win-x64
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed: $LASTEXITCODE" }

if (-not $SkipTests) {
    & $DotNetPath restore $testProject --configfile $nugetConfig
    if ($LASTEXITCODE -ne 0) { throw "Test restore failed: $LASTEXITCODE" }
    # 実行中の配布版やRelease版と競合しない隔離構成でテストする
    & $DotNetPath run --project $testProject --configuration AutomatedTest --no-restore
    if ($LASTEXITCODE -ne 0) { throw "Automated tests failed: $LASTEXITCODE" }
}

& $DotNetPath publish $projectFile `
    --configuration $Configuration `
    --runtime win-x64 `
    --self-contained true `
    --output $publishDir `
    -p:BaseOutputPath="$projectRoot\.publish-build\bin\" `
    -p:PublishSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }

$exe = Join-Path $publishDir "BluetoothBatteryMonitor.exe"
if (-not (Test-Path -LiteralPath $exe)) { throw "EXE was not created: $exe" }
Write-Host "Build completed: $exe"
