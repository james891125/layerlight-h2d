# Windows PowerShell 7 / .NET Framework 4.8
# Build the read-only P3C compatibility probe without altering the H2D widget.
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$source = Join-Path $PSScriptRoot 'src'
$targetDir = Join-Path $PSScriptRoot 'P3C-Probe'
$ca = Join-Path $env:ProgramFiles 'Bambu Studio/resources/cert/printer.cer'
$expectedHash = 'CE1E1535CB62E7064EDC87548A550E48F93DEA4DDCF3BCC08B2DB088BFBC1501'
if (-not (Test-Path -LiteralPath $ca)) {
    throw 'Cannot find official Bambu Studio certificate bundle. Install Bambu Studio in the standard location.'
}
if ((Get-FileHash -LiteralPath $ca -Algorithm SHA256).Hash -ne $expectedHash) {
    throw 'Printer CA bundle differs from reviewed version. Verify official Bambu Studio version; do not skip certificate verification.'
}
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw '64-bit .NET Framework compiler not found.' }
New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
$arguments = @(
    '/nologo', '/optimize+', '/platform:anycpu', '/codepage:65001',
    "/r:$framework/System.dll",
    "/r:$framework/System.Core.dll",
    "/r:$framework/System.Web.Extensions.dll",
    "/r:$framework/System.Security.dll",
    "/resource:$ca,printer-ca.pem",
    '/target:exe', '/main:LayerLight.P3CProbe',
    "/out:$targetDir/LayerLight-P3C-Probe.exe",
    (Join-Path $source 'PrinterLink.cs'),
    (Join-Path $source 'Telemetry.cs'),
    (Join-Path $PSScriptRoot 'tools/P3CProbe.cs')
)
& $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw 'P3C probe compilation failed.' }
Write-Host "Built: $targetDir/LayerLight-P3C-Probe.exe"
Write-Host 'Run the EXE from a console to read connectivity + schema diagnostics.'
