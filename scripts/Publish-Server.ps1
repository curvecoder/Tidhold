<#
.SYNOPSIS
Builds the release archives of Tidhold (ADR 0012): tidhold-<version>-<rid>.tar.gz, SHA256SUMS.txt and its signature
SHA256SUMS.txt.sig (ADR 0017), in
<ARTIFACTS_ROOT>\Tidhold\dist unless -OutputDirectory says otherwise.

.DESCRIPTION
Builds the interface, publishes the server and tidholdctl self-contained for each runtime, adds the deploy files and
release.json, then writes the archive with Unix modes and its checksum. The version comes from the Git tags (MinVer).
#>
[CmdletBinding()]
param (
    [string[]]$RuntimeIdentifiers = @("linux-x64", "linux-arm64"),
    # Empty means the artifacts folder: Windows PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults.
    [string]$OutputDirectory = "",
    # The maintainer's private key (ADR 0017). It never enters the repository.
    [string]$SigningKey = $(if ($env:TIDHOLD_SIGNING_KEY) { $env:TIDHOLD_SIGNING_KEY } else { Join-Path $HOME ".tidhold\release-signing.pem" })
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $root

# Same rule as verify.ps1 and Directory.Build.props: regenerable files stay out of the synchronised folder.
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT } else { "D:\Claude\Temp" }
$work = Join-Path $artifactsRoot "Tidhold\publish"
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $artifactsRoot "Tidhold\dist" }

function Assert-LastExitCode ($message) {
    if ($LASTEXITCODE -ne 0) { throw "$message (exit code: $LASTEXITCODE)" }
}

# Checked before the long build: a release without its signature cannot be installed by tidholdctl.
if (-not (Test-Path $SigningKey)) {
    throw "The release signing key $SigningKey was not found. Create it once with: dotnet run --project tools/Tidhold.Packaging -- keys $SigningKey deploy/release-signing.pub"
}
if (-not (Test-Path (Join-Path $root "deploy\release-signing.pub"))) {
    throw "deploy/release-signing.pub is missing: installations would have no key to check releases with."
}

$version = (dotnet msbuild src/Tidhold.Server/Tidhold.Server.csproj -t:MinVer -getProperty:MinVerVersion -nologo).Trim()
Assert-LastExitCode "Reading the version failed"
Write-Host "Version $version"

npm --prefix web ci --no-fund --no-audit
Assert-LastExitCode "npm ci failed"
npm --prefix web run build
Assert-LastExitCode "The interface build failed"

# A release names no folder of the machine that built it: its parent folders, the user profile and the words of an
# optional private list (one per line, kept next to the signing key and never in the repository) must not appear in
# any file of the archive.
$traceTerms = @((Split-Path $root), $env:USERPROFILE, $artifactsRoot)
$privateTerms = Join-Path (Split-Path $SigningKey) "release-private-terms.txt"
if (Test-Path $privateTerms) {
    $traceTerms += @(Get-Content $privateTerms | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
# The checksum file lists the archives of this run only: a line left by an earlier build would point to an archive
# that is not part of the release.
$sums = Join-Path $OutputDirectory "SHA256SUMS.txt"
if (Test-Path $sums) { Remove-Item $sums }
foreach ($rid in $RuntimeIdentifiers) {
    $staging = Join-Path $work $rid
    if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }

    # TidholdRelease maps the source and build folders to /_/ in binaries and debug files (Directory.Build.props).
    dotnet publish src/Tidhold.Server/Tidhold.Server.csproj -c Release -r $rid --self-contained -o (Join-Path $staging "server") -nologo -v q -p:TidholdRelease=true
    Assert-LastExitCode "Publishing the server for $rid failed"
    dotnet publish src/Tidhold.Ctl/Tidhold.Ctl.csproj -c Release -r $rid --self-contained -o (Join-Path $staging "ctl") -nologo -v q -p:TidholdRelease=true
    Assert-LastExitCode "Publishing tidholdctl for $rid failed"

    Copy-Item -Recurse (Join-Path $root "deploy") (Join-Path $staging "deploy")
    Copy-Item (Join-Path $root "README.md"), (Join-Path $root "README.fr.md"), (Join-Path $root "LICENSE") $staging
    Copy-Item -Recurse (Join-Path $root "docs") (Join-Path $staging "docs")
    [System.IO.File]::WriteAllText((Join-Path $staging "release.json"), "{`"version`":`"$version`",`"runtime`":`"$rid`"}")

    dotnet run --project tools/Tidhold.Packaging -c Release -- traces $staging @traceTerms
    Assert-LastExitCode "The release for $rid holds a path or word of this machine (listed above). Nothing was written"

    $archive = Join-Path $OutputDirectory "tidhold-$version-$rid.tar.gz"
    dotnet run --project tools/Tidhold.Packaging -c Release -- $staging $archive `
        server/Tidhold.Server server/createdump ctl/tidholdctl ctl/createdump `
        deploy/install.sh deploy/bin/tidhold-start deploy/bin/tidholdctl deploy/libreoffice/tidhold-soffice deploy/thumbnails/tidhold-thumbnail
    Assert-LastExitCode "Writing the archive for $rid failed"
    Write-Host "Wrote $archive"
}

dotnet run --project tools/Tidhold.Packaging -c Release -- sign $sums $SigningKey (Join-Path $root "deploy\release-signing.pub")
Assert-LastExitCode "Signing $sums failed"
Write-Host "Wrote $sums.sig"
