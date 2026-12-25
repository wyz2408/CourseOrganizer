param([ValidateSet('Debug','Release')][string]$Configuration='Release',[switch]$Publish)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
if ($env:OS -ne 'Windows_NT') { throw 'WinUI 3 构建需要 Windows。' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '请先安装 .NET 8 SDK 与 Visual Studio Windows 应用开发工具。' }
New-Item -ItemType Directory -Path artifacts -Force | Out-Null
& dotnet --info | Out-File artifacts/build-environment.txt
& dotnet run --project tests/CourseOrganizer.Tests -c $Configuration 2>&1 | Tee-Object artifacts/core-tests.txt
if ($LASTEXITCODE -ne 0) { throw '核心测试未通过，停止构建。' }
& dotnet build src/CourseOrganizer.App/CourseOrganizer.App.csproj -c $Configuration -p:Platform=x64 -bl:artifacts/build.binlog "-flp:logfile=artifacts/build.log;verbosity=normal;encoding=UTF-8"
if ($LASTEXITCODE -ne 0) { throw 'WinUI 编译失败，请查看 artifacts/build.log 中的首条错误。' }
if ($Publish) {
 $output=Join-Path (Get-Location) ('artifacts/publish-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
 & dotnet publish src/CourseOrganizer.App/CourseOrganizer.App.csproj -c $Configuration -r win-x64 --self-contained true -p:Platform=x64 -o $output
 if ($LASTEXITCODE -ne 0) { throw '发布失败。' }
 Copy-Item docs (Join-Path $output 'docs') -Recurse
 Copy-Item README.md (Join-Path $output 'README.md')
 Write-Host "发布完成：$output"
 Write-Host '请将整个发布目录放到用户可写位置运行，不要只复制 EXE。'
}
