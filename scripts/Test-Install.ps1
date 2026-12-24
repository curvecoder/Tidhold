<#
.SYNOPSIS
Installs Tidhold with deploy/get-tidhold.sh in a throwaway Debian container, from signed release files built by
Publish-Server.ps1, and checks that it starts. Nothing is installed on this machine.
.PARAMETER ReleaseDirectory
Folder that holds the archives, SHA256SUMS.txt and SHA256SUMS.txt.sig.
.PARAMETER Image
Debian or Ubuntu image to install into.
#>
param(
    [Parameter(Mandatory)][string]$ReleaseDirectory,
    [string]$Image = "debian:12"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$archive = Get-ChildItem $ReleaseDirectory -Filter "tidhold-*-linux-x64.tar.gz" | Select-Object -First 1
if (-not $archive) { throw "No linux-x64 archive in $ReleaseDirectory." }
$version = $archive.Name -replace '^tidhold-(.+)-linux-x64\.tar\.gz$', '$1'

$stage = Join-Path ([IO.Path]::GetTempPath()) "tidhold-install-test-$([guid]::NewGuid().ToString('N'))"
$files = Join-Path $stage "releases\v$version"
$api = Join-Path $stage "api\repos\curvecoder\Tidhold\releases"
New-Item -ItemType Directory -Force $files, $api | Out-Null
try {
    Copy-Item (Join-Path $ReleaseDirectory "*") $files
    # The latest-release answer of the GitHub API, reduced to the field get-tidhold.sh reads.
    [IO.File]::WriteAllText((Join-Path $api "latest"), "{`n  `"tag_name`": `"v$version`"`n}`n")
    $test = Join-Path $root "scripts\install-test"
    # Windows PowerShell 5.1 turns each line a native command writes on stderr into an error, which "Stop" makes fatal.
    # The install script writes its notes there, so only the exit code decides.
    $ErrorActionPreference = "Continue"
    docker run --rm --user root --entrypoint sh `
        -v "${stage}\releases:/releases:ro" -v "${stage}\api:/api:ro" `
        -v "${test}:/test-stubs:ro" -v "$(Join-Path $root 'deploy\get-tidhold.sh'):/test-stubs-get/get-tidhold.sh:ro" `
        $Image -c "mkdir /test && cp /test-stubs/* /test-stubs-get/* /test/ && sh /test/run.sh $version" 2>&1 | ForEach-Object { "$_" }
    $ErrorActionPreference = "Stop"
    if ($LASTEXITCODE -ne 0) { throw "The installation test failed (exit $LASTEXITCODE)." }
}
finally {
    Remove-Item -Recurse -Force $stage
}
