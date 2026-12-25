[CmdletBinding()]
param(
    [switch] $SelfContained,
    [switch] $Offline
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if ($env:OS -ne 'Windows_NT' -or [System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
        throw 'Use x64 PowerShell on Windows.'
    }
    $sdk = dotnet --version
    if ($LASTEXITCODE -or $sdk -notmatch '^(9|10)\.') { throw 'Use the x64 .NET 10 SDK or the local SDK 9 compatibility build.' }
    $compat = $sdk.StartsWith('9.')
    if ($compat -and $SelfContained) { throw 'Portable releases require the .NET 10 SDK.' }
    if ($compat) { Write-Warning 'SDK 9 is out of support. This compatibility build is for local development.' }

    $name = if ($SelfContained) { 'CueDesk-portable-win-x64' } elseif ($compat) { 'CueDesk-compat-net9-win-x64' } else { 'CueDesk-win-x64' }
    $out = Join-Path 'dist' ([guid]::NewGuid().ToString('N'))
    $restore = @()
    if ($Offline) {
        $source = New-Item -ItemType Directory -Force -Path 'dist/offline'
        $restore = @('--source', $source.FullName, '-p:NuGetAudit=false')
    }
    dotnet restore Checks @restore
    if ($LASTEXITCODE) { throw 'Restore failed.' }
    dotnet run --project Checks -c Release --no-restore
    if ($LASTEXITCODE) { throw 'Checks failed.' }
    if ($SelfContained) {
        dotnet restore CueDesk -r win-x64 -p:SelfContained=true @restore
        if ($LASTEXITCODE) { throw 'Missing portable runtime packs. Use the default build or run the portable workflow on GitHub.' }
        dotnet publish CueDesk -c Release -r win-x64 --self-contained true --no-restore -o $out
    } else {
        dotnet publish CueDesk -c Release --no-self-contained --no-restore -o $out
    }
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    $result = Start-Process -FilePath "$out/CueDesk.exe" -ArgumentList '--check' -WindowStyle Hidden -PassThru
    try {
        if (!$result.WaitForExit(20000)) { $result.Kill(); throw 'Smoke test timed out.' }
        if ($result.ExitCode) { throw 'Packaged smoke test failed.' }
    } finally { $result.Dispose() }

    Copy-Item -Path LICENSE,README.md,README.zh-CN.md,examples,docs -Destination $out -Recurse
    $zip = "dist/$name.zip"
    Compress-Archive -Path "$out/*" -DestinationPath $zip -Force
    (Get-FileHash $zip -Algorithm SHA256).Hash + "  $name.zip" | Set-Content "$zip.sha256" -Encoding ascii
    Write-Host "Tested $zip. Extract all files together."
} finally { Pop-Location }
