param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath (Join-Path $fx 'csc.exe'))) { $fx = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319' }
$csc = Join-Path $fx 'csc.exe'
$common = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001','/warnaserror+', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll','/r:System.Security.dll', ('/r:'+(Join-Path $fx 'System.Web.Extensions.dll')), ('/r:'+(Join-Path $fx 'Microsoft.VisualBasic.dll')), ('/win32icon:'+(Join-Path $PSScriptRoot 'Remote.ico')), (Join-Path $PSScriptRoot 'Config.cs'), (Join-Path $PSScriptRoot 'Program.cs'), (Join-Path $PSScriptRoot 'NativeRdp.cs'), (Join-Path $PSScriptRoot 'Chrome.cs'), (Join-Path $PSScriptRoot 'Version.cs'))
$versionSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Version.cs') -Raw -Encoding UTF8
$version = [regex]::Match($versionSource, 'const string Version\s*=\s*"(\d+\.\d+\.\d+)"').Groups[1].Value
if (!$version) { throw 'Missing release version.' }
$out = Join-Path $root ('远程连接-v'+$version+'.exe')
& $csc '/target:winexe' ('/out:'+$out) @common
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
if ($Test) {
    $testExe = Join-Path $env:TEMP ('RemoteDesktopList-Test-'+[Guid]::NewGuid().ToString('N')+'.exe')
    try {
        & $csc '/target:exe' '/main:RemoteDesktopList.Tests' ('/out:'+$testExe) @common (Join-Path $PSScriptRoot 'Tests.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        & $testExe
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    } finally { if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe } }
}
Get-Item -LiteralPath $out
