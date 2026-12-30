$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$instDir = $PSScriptRoot
$coreDir = Join-Path $root 'core'
$stageDir = Join-Path $instDir 'staging'
$releaseDir = Join-Path $root 'release'
$payloadZip = Join-Path $instDir 'payload.zip'
$iconPath = Join-Path $instDir 'tunbridge.ico'
$manifestPath = Join-Path $instDir 'app.manifest'

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path $csc)) { throw "未找到 .NET Framework 4.x 编译器: $csc" }

Write-Host "[1/5] 清理构建暂存目录..."
if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
if (Test-Path $payloadZip) { Remove-Item -Force $payloadZip }
New-Item -ItemType Directory -Force -Path (Join-Path $stageDir 'core') | Out-Null
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

Write-Host "[2/5] 编译 TunBridge.exe (x64, UAC+DPI清单, 内嵌图标)..."
$exeOut = Join-Path $root 'TunBridge.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
  "/win32icon:$iconPath" `
  "/win32manifest:$manifestPath" `
  "/out:$exeOut" `
  "/reference:$fw\WPF\PresentationFramework.dll" `
  "/reference:$fw\WPF\PresentationCore.dll" `
  "/reference:$fw\WPF\WindowsBase.dll" `
  "/reference:$fw\System.Xaml.dll" `
  "/reference:$fw\System.dll" `
  "/reference:$fw\System.Core.dll" `
  "/reference:$fw\System.Management.dll" `
  "/reference:$fw\System.Windows.Forms.dll" `
  "/reference:$fw\System.Drawing.dll" `
  (Join-Path $root 'src\ModelsAndCore.cs') `
  (Join-Path $root 'src\MainWindow.cs')
if ($LASTEXITCODE -ne 0) { throw "TunBridge 编译失败 (exit $LASTEXITCODE)" }
Copy-Item $exeOut (Join-Path $stageDir 'TunBridge.exe') -Force

Write-Host "[3/5] 编译 Uninstall.exe..."
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
  "/win32icon:$iconPath" `
  "/win32manifest:$manifestPath" `
  "/out:$(Join-Path $stageDir 'Uninstall.exe')" `
  "/reference:$fw\WPF\PresentationFramework.dll" `
  "/reference:$fw\WPF\PresentationCore.dll" `
  "/reference:$fw\WPF\WindowsBase.dll" `
  "/reference:$fw\System.Xaml.dll" `
  "/reference:$fw\System.dll" `
  "/reference:$fw\System.Core.dll" `
  (Join-Path $instDir 'UninstallApp.cs')
if ($LASTEXITCODE -ne 0) { throw "UninstallApp.cs 编译失败 (exit $LASTEXITCODE)" }

Write-Host "[4/5] 打包 Mihomo 内核、Wintun 与 GeoIP/GeoSite 规则库..."
foreach ($f in @('mihomo.exe','wintun.dll','geoip.metadb','geosite.dat')) {
  $src = Join-Path $coreDir $f
  if (-not (Test-Path $src)) { throw "缺少内核依赖: $src" }
  Copy-Item $src (Join-Path $stageDir "core\$f") -Force
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "[5/5] 编译单文件安装程序 release\TunBridge_Setup_v1.0.exe..."
$outSetup = Join-Path $releaseDir 'TunBridge_Setup_v1.0.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
  "/win32icon:$iconPath" `
  "/win32manifest:$manifestPath" `
  "/resource:$payloadZip,TunBridge.payload.zip" `
  "/out:$outSetup" `
  "/reference:$fw\WPF\PresentationFramework.dll" `
  "/reference:$fw\WPF\PresentationCore.dll" `
  "/reference:$fw\WPF\WindowsBase.dll" `
  "/reference:$fw\System.Xaml.dll" `
  "/reference:$fw\System.dll" `
  "/reference:$fw\System.Core.dll" `
  "/reference:$fw\System.IO.Compression.dll" `
  "/reference:$fw\System.Windows.Forms.dll" `
  "/reference:$fw\System.Drawing.dll" `
  (Join-Path $instDir 'SetupApp.cs')
if ($LASTEXITCODE -ne 0) { throw "SetupApp.cs 编译失败 (exit $LASTEXITCODE)" }

Remove-Item -Recurse -Force $stageDir
Remove-Item -Force $payloadZip

$info = Get-Item $outSetup
Write-Host ""
Write-Host ("打包成功: {0} ({1:N2} MB)" -f $info.FullName, ($info.Length / 1MB))
