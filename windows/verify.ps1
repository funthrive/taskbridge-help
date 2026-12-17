# Windows x64, synthetic files only. Supply an unused local NTFS directory
# under a disposable development folder (not Windows, AppData, or a user home).
param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference='Stop'
$dest=[IO.Path]::GetFullPath($OutputDirectory)
& (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $dest -ServerHost 'support.example.com' -Tests
$keys=@('RB_TEST_ROOT','RB_VISUAL_ONLY','RB_HELP_TEST_PACKAGE','RB_HELP_EVIDENCE')
$previous=@{}
foreach($k in $keys){ $previous[$k]=[Environment]::GetEnvironmentVariable($k,'Process') }
Push-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
try {
    $root=Join-Path $dest ('sandbox-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
    $null=New-Item -ItemType Directory -Path "$root\links","$root\unselected"
    Set-Content -LiteralPath "$root\fixtures.only" -Value 'synthetic'
    Set-Content -LiteralPath "$root\unselected\stay.txt" -Value 'outside'
    $junction=New-Item -ItemType Junction -Path "$root\links\link" -Target "$root\unselected"
    $env:RB_TEST_ROOT=$root
    $env:RB_VISUAL_ONLY=Join-Path $dest ('ui-fixture-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
    $null=New-Item -ItemType Directory -Path $env:RB_VISUAL_ONLY
    $env:RB_HELP_EVIDENCE=$dest
    $env:RB_HELP_TEST_PACKAGE=Join-Path $dest 'TaskBridge-Local.exe'
    $test=Join-Path $dest 'Checks.exe'
    try {
        & $test
        if($LASTEXITCODE){throw 'Local checks failed'}
        & $test --crash-test
        if($LASTEXITCODE -ne 23){throw 'Expected the isolated test process to exit at the checkpoint'}
        & $test --recover-test
        if($LASTEXITCODE){throw 'Recovery checks failed'}
        & $test --choice-prepare
        if($LASTEXITCODE){throw 'Could not build the receipt-order fixture'}
        & $test --choice-restart
        if($LASTEXITCODE){throw 'Restarted receipt choice checks failed'}
        & $test --alias-prepare
        if($LASTEXITCODE){throw 'Could not build the receipt-alias fixture'}
        $aliasRoot=[IO.Path]::GetFullPath((Join-Path $root 'history-alias'))
        $original=Join-Path $aliasRoot 'B'
        $moved=Join-Path $aliasRoot 'B-original'
        $target=Join-Path $aliasRoot 'A'
        if(!$aliasRoot.StartsWith("$root\",[StringComparison]::OrdinalIgnoreCase)-or
           !(Test-Path -LiteralPath $original -PathType Container)-or
           !(Test-Path -LiteralPath $target -PathType Container)-or
           (Test-Path -LiteralPath $moved)){throw 'Alias fixture scope changed'}
        Move-Item -LiteralPath $original -Destination $moved
        $alias=New-Item -ItemType Junction -Path $original -Target $target
        try{
            & $test --alias-check
            if($LASTEXITCODE){throw 'Receipt-alias checks failed'}
        }finally{
            $named=Get-Item -LiteralPath $original -Force
            if($named.LinkType -eq 'Junction' -and $named.FullName -eq $original -and
               ($named.Target -join '') -eq $target -and $original.StartsWith("$root\")){
                [IO.Directory]::Delete($named.FullName,$false)
            }
        }
    } finally {
        # Remove just the fixture link, not its destination.
        $link=Get-Item -LiteralPath "$root\links\link" -Force
        if($link.LinkType -eq 'Junction' -and $link.FullName -eq "$root\links\link" -and
           ($link.Target -join '') -eq "$root\unselected" -and $root.StartsWith("$dest\sandbox-")) {
            [IO.Directory]::Delete($link.FullName,$false)
        }
    }
    & (Join-Path $dest 'VisualChecks.exe')
    if($LASTEXITCODE){throw 'Off-screen UI checks failed'}
    python -B -m unittest test_help
    if($LASTEXITCODE){throw 'HTTP checks failed'}
    python -X utf8 -B -u check_web.py
    if($LASTEXITCODE){throw 'Browser checks failed'}
} finally {
    foreach($k in $keys){[Environment]::SetEnvironmentVariable($k,$previous[$k],'Process')}
    Pop-Location
}
