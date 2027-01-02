<#
.SYNOPSIS
Builds the packages of Tidhold Sync (ADR 0060): an installer for Windows, an AppImage for Linux, the packages of their
updates, and an archive of the program without a window. Adds them to SHA256SUMS.txt and signs it.

.DESCRIPTION
Writes to <ARTIFACTS_ROOT>\Tidhold\dist unless -OutputDirectory says otherwise. For a release that also has the server,
run Publish-Server.ps1 first with the same folder: it starts the checksum file again, and this script completes it.
Everything is built on Windows. The version comes from the Git tags (MinVer).
#>
[CmdletBinding()]
param (
    [string[]]$DesktopRuntimes = @("win-x64", "linux-x64"),
    [string[]]$ServiceRuntimes = @("linux-x64", "linux-arm64"),
    # Empty means the artifacts folder: Windows PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults.
    [string]$OutputDirectory = "",
    # For a trial of the updates only. A release takes its version from its tag. A trial has its own keys and folder:
    # signed with the key of the releases, a package of version 99 would be accepted by every installation.
    [string]$Version = "",
    # The maintainer's private key (ADR 0017). It never enters the repository.
    [string]$SigningKey = $(if ($env:TIDHOLD_SIGNING_KEY) { $env:TIDHOLD_SIGNING_KEY } else { Join-Path $HOME ".tidhold\release-signing.pem" }),
    # The public key of a trial, which goes into its packages.
    [string]$PublicKey = ""
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $root

if ($Version -and -not ($PSBoundParameters.ContainsKey('SigningKey') -and $PublicKey -and $OutputDirectory)) {
    throw "-Version is for a trial: give it -SigningKey, -PublicKey and -OutputDirectory of its own."
}

$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT } else { "D:\Claude\Temp" }
$work = Join-Path $artifactsRoot "Tidhold\publish-sync"
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $artifactsRoot "Tidhold\dist" }
if (-not $PublicKey) { $PublicKey = Join-Path $root "deploy\release-signing.pub" }

function Assert-LastExitCode ($message) {
    if ($LASTEXITCODE -ne 0) { throw "$message (exit code: $LASTEXITCODE)" }
}

# Checked before the long build: installations refuse an update without its signature.
if (-not (Test-Path $SigningKey)) { throw "The release signing key $SigningKey was not found." }

dotnet tool restore
Assert-LastExitCode "Restoring the tools failed"
$versionArguments = @()
if ($Version) {
    $versionArguments = @("-p:MinVerVersionOverride=$Version", "-p:TidholdPublicKey=$PublicKey")
}
else {
    $Version = (dotnet msbuild src/Tidhold.Sync.Desktop/Tidhold.Sync.Desktop.csproj -t:MinVer -getProperty:MinVerVersion -nologo).Trim()
    Assert-LastExitCode "Reading the version failed"
}
Write-Host "Version $Version"

# A release names no folder of the machine that built it, as in Publish-Server.ps1.
$traceTerms = @((Split-Path $root), $env:USERPROFILE, $artifactsRoot)
$privateTerms = Join-Path (Split-Path $SigningKey) "release-private-terms.txt"
if (Test-Path $privateTerms) {
    $traceTerms += @(Get-Content $privateTerms | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Publish-Program ($project, $rid, $staging) {
    dotnet publish "src/$project/$project.csproj" -c Release -r $rid --self-contained -o $staging -nologo -v q -p:TidholdRelease=true @versionArguments
    Assert-LastExitCode "Publishing $project for $rid failed"
}

# The debug files of the graphic libraries alone weigh more than the application.
function Complete-Staging ($staging, $rid) {
    Get-ChildItem $staging -Filter "*.pdb" -Recurse | Remove-Item
    Copy-Item (Join-Path $root "LICENSE"), (Join-Path $root "src\Tidhold.Sync.Desktop\THIRD-PARTY-NOTICES.txt") $staging
    dotnet run --project tools/Tidhold.Packaging -c Release -- traces $staging @traceTerms
    Assert-LastExitCode "The package for $rid holds a path or word of this machine (listed above). Nothing was written"
}

New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$written = @()
foreach ($rid in $DesktopRuntimes) {
    $staging = Join-Path $work "desktop-$rid"
    $packages = Join-Path $work "packages-$rid"
    $staging, $packages | Where-Object { Test-Path $_ } | ForEach-Object { Remove-Item -Recurse -Force $_ }

    # The program without a window comes with the application: both use the same settings and the same state.
    Publish-Program "Tidhold.Sync.Desktop" $rid $staging
    Publish-Program "Tidhold.Sync.Cli" $rid $staging
    Complete-Staging $staging $rid

    $isWindowsPackage = $rid.StartsWith("win")
    $pack = @("--packId", "TidholdSync", "--packVersion", $Version, "--packDir", $staging, "--packTitle", "Tidhold Sync", "--packAuthors", "curvecoder",
        "--outputDir", $packages, "--runtime", $rid, "--channel", $rid, "--delta", "None")
    if ($isWindowsPackage) {
        dotnet vpk "[win]" --skip-updates pack @pack --mainExe "Tidhold.Sync.Desktop.exe" --icon "src/Tidhold.Sync.Desktop/Icons/app.ico" --shortcuts StartMenuRoot
    }
    else {
        dotnet vpk "[linux]" --skip-updates pack @pack --mainExe "Tidhold.Sync.Desktop" --icon "src/Tidhold.Sync.Desktop/Icons/app.png" --categories "Network"
    }
    Assert-LastExitCode "Packing Tidhold Sync for $rid failed"

    $kept = Get-ChildItem $packages | Where-Object { $_.Name -like "*-full.nupkg" -or $_.Name -like "*Setup.exe" -or $_.Name -like "*.AppImage" -or $_.Name -eq "releases.$rid.json" }
    foreach ($file in $kept) {
        Copy-Item $file.FullName $OutputDirectory
        $written += Join-Path $OutputDirectory $file.Name
    }
}

foreach ($rid in $ServiceRuntimes) {
    $staging = Join-Path $work "service-$rid"
    if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
    Publish-Program "Tidhold.Sync.Cli" $rid $staging
    Complete-Staging $staging $rid
    $archive = Join-Path $OutputDirectory "tidhold-sync-$Version-$rid.tar.gz"
    dotnet run --project tools/Tidhold.Packaging -c Release -- $staging $archive tidhold-sync createdump
    Assert-LastExitCode "Writing the archive for $rid failed"
    $written += $archive
}

dotnet run --project tools/Tidhold.Packaging -c Release -- sums @written
Assert-LastExitCode "Writing the checksums failed"
$sums = Join-Path $OutputDirectory "SHA256SUMS.txt"
dotnet run --project tools/Tidhold.Packaging -c Release -- sign $sums $SigningKey $PublicKey
Assert-LastExitCode "Signing $sums failed"
$written + "$sums.sig" | ForEach-Object { Write-Host "Wrote $_" }
