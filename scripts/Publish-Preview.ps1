param(
    [string]$DotnetPath = "dotnet"
)
$ErrorActionPreference = "Stop"
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$output = Join-Path $root "artifacts\DesktopZones-0.7.0-test-win-x64"
& $DotnetPath publish (Join-Path $root "src\DesktopZones.App\DesktopZones.App.csproj") -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $output
if ($LASTEXITCODE -ne 0) { throw "Publish failed: $LASTEXITCODE" }
Copy-Item -LiteralPath (Join-Path $root "docs\测试版使用说明.md") -Destination (Join-Path $output "README.md") -Force
Copy-Item -LiteralPath (Join-Path $root "docs\原桌面图标去重验证.md") -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $root "docs\真实环境验收.md") -Destination $output -Force
$demoLauncher = "@echo off`r`nstart `"`" `"%~dp0DesktopZones.App.exe`" --demo`r`n"
[IO.File]::WriteAllText((Join-Path $output "Start-Demo.cmd"), $demoLauncher, [Text.Encoding]::ASCII)
Write-Host "Ready: $output\DesktopZones.App.exe"
Write-Host "Copy the whole folder, not just the exe."
