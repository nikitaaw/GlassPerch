$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wm = Join-Path $env:WINDIR 'System32\WinMetadata'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$icon = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $icon)) {
    & (Join-Path $root 'make-icon.ps1')
}

$sources = Get-ChildItem (Join-Path $root 'src') -Recurse -Filter *.cs | ForEach-Object { $_.FullName }
$out = Join-Path $dist 'GlassPerch.exe'
$refs = @(
    (Join-Path $fx 'WPF\PresentationFramework.dll'),
    (Join-Path $fx 'WPF\PresentationCore.dll'),
    (Join-Path $fx 'WPF\WindowsBase.dll'),
    (Join-Path $fx 'System.Xaml.dll'),
    (Join-Path $fx 'System.dll'),
    (Join-Path $fx 'System.Core.dll'),
    (Join-Path $fx 'System.Drawing.dll'),
    (Join-Path $fx 'System.Windows.Forms.dll'),
    (Join-Path $fx 'System.Web.Extensions.dll'),
    (Join-Path $fx 'System.Management.dll'),
    (Join-Path $fx 'Microsoft.CSharp.dll'),
    (Join-Path $fx 'System.Runtime.dll'),
    (Join-Path $wm 'Windows.Foundation.winmd'),
    (Join-Path $wm 'Windows.Media.winmd'),
    (Join-Path $wm 'Windows.Storage.winmd')
)
$args = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    ('/out:' + $out),
    ('/win32manifest:' + (Join-Path $root 'app.manifest')),
    ('/win32icon:' + $icon)
)
if (Test-Path (Join-Path $root 'AssemblyInfo.cs')) { $sources += (Join-Path $root 'AssemblyInfo.cs') }
foreach ($r in $refs) { $args += ('/r:' + $r) }
$args += $sources
& (Join-Path $fx 'csc.exe') @args
if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }
Write-Host ("built " + $out)
