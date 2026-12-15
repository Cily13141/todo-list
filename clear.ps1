$ErrorActionPreference = 'Stop'


$frameworkPath = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compilerPath = Join-Path $frameworkPath 'csc.exe'
$sourcePath    = $PSScriptRoot
$outputName    = '清空清单.exe'

# 只编译「核心数据层 + 清空工具」。所有 GlassWidget 的分片（界面）以及依赖界面的测试文件都不参与，
# 否则它们会连带要求主窗口的字段与方法，编译必然失败。
# 清空工具只需要数据层。2026-10 源码合并后按职责重排，凡是含 partial class GlassWidget
# 或界面逻辑的文件都必须排除，否则会连带要求主窗口字段而编译失败。
# Data.cs 与 Storage.cs 不含界面类，因此保留在编译范围内。
$excluded = @(
    'ClearTool.cs',
    'Glass.cs',
    'Widgets.cs',
    'Tests.cs',
    'Migration.cs',
    'MonthlyReflection.cs',
    'Reflections.cs',
    'Habits.cs',
    'BatchWidget.cs'
)

$sources = @(Get-ChildItem -LiteralPath $sourcePath -Filter '*.cs' |
    Where-Object { $excluded -notcontains $_.Name } |
    Select-Object -ExpandProperty FullName)
# 清空工具自己的入口文件（被排除在批量筛选之外）
$sources += Join-Path $sourcePath 'ClearTool.cs'

$arguments = @('/nologo','/target:winexe','/optimize+','/platform:anycpu','/main:ClearProgram',('/out:' + (Join-Path $sourcePath $outputName)))
$iconPath = Join-Path $sourcePath 'icon.ico'
if (Test-Path $iconPath) { $arguments += '/win32icon:' + $iconPath }
foreach ($referenceName in @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Xaml.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll')) {
    $arguments += '/reference:' + (Join-Path $frameworkPath $referenceName)
}
foreach ($referenceName in @('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll')) {
    $arguments += '/reference:' + (Join-Path (Join-Path $frameworkPath 'WPF') $referenceName)
}
$arguments += $sources

& $compilerPath @arguments
if ($LASTEXITCODE -ne 0) { throw '清空工具编译失败' }

Write-Host "编译完成：$outputName"
