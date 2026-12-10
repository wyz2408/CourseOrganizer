param([Parameter(Mandatory=$true)][string]$Source,[string]$Destination=(Join-Path $env:LOCALAPPDATA 'Programs\CourseOrganizer'))
$ErrorActionPreference='Stop'
$Source=(Resolve-Path $Source).Path
$Destination=[IO.Path]::GetFullPath($Destination)
if (!(Test-Path (Join-Path $Source '课程文件整理.exe'))) { throw '来源不是完整 Windows 发布目录。' }
if ($Source.TrimEnd('\') -eq $Destination.TrimEnd('\')) { throw '来源与目标相同。' }
if ($Destination.StartsWith($Source.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) { throw '目标不能在来源目录内部。' }
if (Test-Path (Join-Path $Source 'Data')) { throw '发布源含用户 Data。请使用干净的发布目录。' }
foreach ($protected in @($env:ProgramFiles,${env:ProgramFiles(x86)},$env:windir)) {
 if ($protected -and ($Destination -eq $protected -or $Destination.StartsWith($protected.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase))) { throw '请选择普通用户可写的安装目录。' }
}
function Assert-NoLink([string]$path) {
 $cursor=$path
 while ($cursor) {
  if (Test-Path -LiteralPath $cursor) { if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "拒绝链接目录：$cursor" } }
  $parent=Split-Path $cursor -Parent
  if ($parent -eq $cursor) { break }; $cursor=$parent
 }
}
Assert-NoLink $Destination
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$probe=Join-Path $Destination ('.write-'+[Guid]::NewGuid().ToString('N'))
[IO.File]::WriteAllText($probe,'');Remove-Item -LiteralPath $probe
# The running application holds this lease, preventing an in-place update while it is open.
$lease=$null
try {
 $lock=Join-Path $Destination 'Data\App\instance.lock'
 if(Test-Path -LiteralPath $lock) { Assert-NoLink $lock; $lease=[IO.File]::Open($lock,'Open','ReadWrite','None') }
 foreach($file in Get-ChildItem -LiteralPath $Source -File -Recurse -Force) {
  Assert-NoLink $file.FullName
  $relative=$file.FullName.Substring($Source.TrimEnd('\').Length+1)
  $target=Join-Path $Destination $relative; Assert-NoLink $target
  New-Item -ItemType Directory -Force -Path (Split-Path $target -Parent) | Out-Null
  Copy-Item -LiteralPath $file.FullName -Destination $target -Force
 }
} finally { if($lease){$lease.Dispose()} }
Write-Host "已安装到 $Destination。Data 未被覆盖。运行目录中的课程文件整理.exe。"
Write-Host '卸载时关闭程序，保留或移走 Data 后再删除程序文件。没有注册表或系统服务需要清理。'
