# Build locally from reviewed sources. No network access or package installation.
param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true)][string]$ServerHost,
    [switch]$Tests
)
$ErrorActionPreference='Stop'
$dest=[IO.Path]::GetFullPath($OutputDirectory)
if (!(Test-Path -LiteralPath (Split-Path $dest -Parent) -PathType Container) -or
    (Test-Path -LiteralPath $dest) -or $dest -notmatch '^[A-Za-z]:\\') {
    throw 'Choose a new local build directory under an existing parent.'
}
if ($ServerHost -cnotmatch '^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])?$' -or
    $ServerHost.Length -gt 253 -or $ServerHost -match '\.(local|internal|invalid|test)$') {
    throw 'Provide the trusted HTTPS website hostname, without scheme, port, credentials or path.'
}
$dir=New-Item -Path $dest -ItemType Directory
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common=@('/nologo','/utf8output','/codepage:65001','/platform:x64','/optimize+','/r:System.Security.dll')
$gui=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll')
$local=@('Files.cs','Journal.cs')
$main=$local+@('Lease.cs','Window.cs')
function Build-Target([string]$file, [string[]]$options){
    & $compiler @common "/out:$dest\$file" @options
    if ($LASTEXITCODE -ne 0) { throw "Compiler error: $file" }
}
Push-Location -LiteralPath $PSScriptRoot
try {
    $origin=Join-Path $dest 'BuildOrigin.g.cs'
    [IO.File]::WriteAllText($origin,('namespace BridgeFiles {{ static class BuildOrigin {{ public const string Https="https://{0}"; }} }}' -f $ServerHost))
    Build-Target 'TaskBridge-Local.exe' (@('/target:winexe')+$gui+$main+@($origin))
    Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $dest 'TaskBridge-Local.exe')
    if ($Tests) {
        $test=@('/target:exe','/define:TESTS')
        Build-Target 'Checks.exe' ($test+$local+@('Checks.cs'))
        Build-Target 'LeaseChecks.exe' ($test+$local+@('/r:System.Web.Extensions.dll','Lease.cs','LeaseChecks.cs'))
        Build-Target 'VisualChecks.exe' ($test+$gui+$main+@('/main:BridgeFiles.VisualChecks','VisualChecks.cs'))
    }
} finally { Pop-Location }
