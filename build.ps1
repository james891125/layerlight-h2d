param([switch]$Check)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$source = Join-Path $PSScriptRoot 'src'
$release = Join-Path $PSScriptRoot 'Windows_v1.2'
$options = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001')
foreach ($file in 'System.dll','System.Core.dll','System.Web.Extensions.dll','System.Security.dll','System.Xaml.dll') {
    $options += "/r:$framework/$file"
}
foreach ($file in 'WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll') {
    $options += "/r:$wpf/$file"
}
$ca = Join-Path $env:ProgramFiles 'Bambu Studio/resources/cert/printer.cer'
if ((Get-FileHash -LiteralPath $ca -Algorithm SHA256).Hash -ne 'CE1E1535CB62E7064EDC87548A550E48F93DEA4DDCF3BCC08B2DB088BFBC1501') {throw 'Printer CA bundle differs from the reviewed version.'}
$options += "/resource:$source/Widget.xaml,Widget.xaml","/resource:$ca,printer-ca.pem","/win32icon:$source/LayerLight.ico"
$sources = (Get-ChildItem -LiteralPath $source -Filter '*.cs').FullName
$compiler = Join-Path $framework 'csc.exe'
if ($Check) {
    $target = Join-Path $env:TEMP 'LayerLight.WidgetChecks.exe'
    $checksFile = (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'tests/Checks.cs')).FullName
    & $compiler @options /target:exe /main:LayerLight.Checks "/out:$target" @sources $checksFile
    if($LASTEXITCODE -ne 0){throw '檢查程式編譯失敗'}
    & $target $PSScriptRoot
    if($LASTEXITCODE -ne 0){throw '小工具檢查失敗'}
} else {
    New-Item -Path $release -ItemType Directory -Force | Out-Null
    & $compiler @options /target:winexe /main:LayerLight.Entry "/out:$release/LayerLight-H2D.exe" @sources
    if($LASTEXITCODE -ne 0){throw '桌面小工具編譯失敗'}
}
