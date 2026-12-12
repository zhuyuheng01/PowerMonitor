$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "未找到 .NET Framework 64位编译器: $csc"
}

$commonSources = @(
    (Join-Path $root 'src\Models.cs'),
    (Join-Path $root 'src\NvmlInterop.cs'),
    (Join-Path $root 'src\PowerSampler.cs')
)

$guiSources = $commonSources + @(
    (Join-Path $root 'src\UiScale.cs'),
    (Join-Path $root 'src\ProcessTableControl.cs'),
    (Join-Path $root 'src\PowerChartControl.cs'),
    (Join-Path $root 'src\SettingsDialog.cs'),
    (Join-Path $root 'src\MiniForm.cs'),
    (Join-Path $root 'src\MainForm.cs'),
    (Join-Path $root 'src\ProgramGui.cs')
)

$cliSources = $commonSources + @(
    (Join-Path $root 'src\ProgramCli.cs')
)

$guiOut = Join-Path $root 'PowerMonitor.exe'
$cliOut = Join-Path $root 'PowerMonitorCLI.exe'

Write-Host '[1/2] 编译桌面版 PowerMonitor.exe ...' -ForegroundColor Cyan
& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /utf8output `
    /r:System.dll `
    /r:System.Core.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Management.dll `
    /r:System.Runtime.Serialization.dll `
    /out:$guiOut `
    $guiSources

if ($LASTEXITCODE -ne 0) { throw "PowerMonitor.exe 编译失败 (ExitCode=$LASTEXITCODE)" }

Write-Host '[2/2] 编译命令行版 PowerMonitorCLI.exe ...' -ForegroundColor Cyan
& $csc `
    /nologo `
    /target:exe `
    /platform:x64 `
    /optimize+ `
    /utf8output `
    /r:System.dll `
    /r:System.Core.dll `
    /r:System.Management.dll `
    /r:System.Runtime.Serialization.dll `
    /out:$cliOut `
    $cliSources

if ($LASTEXITCODE -ne 0) { throw "PowerMonitorCLI.exe 编译失败 (ExitCode=$LASTEXITCODE)" }

Write-Host ''
Write-Host '编译成功！生成文件：' -ForegroundColor Green
Write-Host "  GUI 桌面版 : $guiOut"
Write-Host "  CLI 终端版 : $cliOut"
