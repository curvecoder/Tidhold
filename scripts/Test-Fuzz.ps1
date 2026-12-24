<#
.SYNOPSIS
Fuzzes Tidhold's parsers with SharpFuzz and AFL++ in a Linux container (ADR 0053).

.DESCRIPTION
Publishes fuzz/Tidhold.Fuzz for Linux, builds the image of fuzz/Dockerfile, then runs AFL++ on each target for -Seconds,
starting from the seeds in fuzz/corpus/<target>. -Parallel runs that many targets at the same time, each in its own
container on one processor, so that a long campaign (-Seconds 7200 or more) ends in hours, not days. Each input that made a parser fail or hang is copied to
fuzz/findings/<target>, where the replay tests of tests/Tidhold.Fuzz.Tests pick it up: review it, fix the parser, and keep
the file as a regression test. Exits with 1 when an input failed. Outside verify.ps1.
See docs/operations/security-tests.md.
#>
[CmdletBinding()]
param (
    [string[]]$Target = @(),
    [int]$Seconds = 300,
    [ValidateRange(1, 64)]
    [int]$Parallel = 1,
    [int]$TimeoutMilliseconds = 5000,
    [string]$Image = "tidhold-fuzz",
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# Same rule as verify.ps1 and Directory.Build.props (charter 1.1).
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT }
                 elseif ($IsLinux -or $IsMacOS) { Join-Path $HOME "Claude/Temp" }
                 else { "D:\Claude\Temp" }
$artifacts = Join-Path $artifactsRoot "Tidhold"
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $artifacts ("fuzz\" + (Get-Date -Format "yyyyMMdd-HHmmss"))
}
# Inside the output folder, so that a second campaign started beside a running one does not replace its harness.
$harness = Join-Path $OutputDirectory "harness"

function Write-Step ($message) {
    Write-Host "`n=== $message ===" -ForegroundColor Cyan
}

function Assert-LastExitCode ($errorMessage) {
    if ($LASTEXITCODE -ne 0) {
        throw "$errorMessage (exit code: $LASTEXITCODE)"
    }
}

$allTargets = Get-ChildItem "fuzz/corpus" -Directory | Select-Object -ExpandProperty Name | Sort-Object
if ($Target.Count -eq 0) {
    $Target = $allTargets
}
$unknown = $Target | Where-Object { $_ -notin $allTargets }
if ($unknown) {
    throw "No seeds in fuzz/corpus for: $($unknown -join ', '). Targets: $($allTargets -join ', ')."
}

Write-Step "Publishing the harness for Linux"
if (Test-Path $harness) { Remove-Item $harness -Recurse -Force }
dotnet publish fuzz/Tidhold.Fuzz -c Release -r linux-x64 --self-contained false -o $harness -nologo -v q
Assert-LastExitCode "The harness did not publish"

Write-Step "Building the image $Image"
# Docker and AFL++ write their progress on stderr, which Windows PowerShell would turn into errors that stop the script.
$ErrorActionPreference = 'Continue'
docker build -q -t $Image fuzz 2>&1 | ForEach-Object { "$_" } | Out-Null
Assert-LastExitCode "The fuzzing image did not build"

# Each target runs in a detached container, at most -Parallel at once. AFL++ is single-threaded, so one container keeps one
# processor busy and the others stay free for the rest of the machine.
$running = @{}
$finished = @()
function Wait-OneTarget {
    $names = @($running.Keys)
    while ($true) {
        foreach ($name in $names) {
            $state = docker inspect -f "{{.State.Running}}" $running[$name] 2>&1 | ForEach-Object { "$_" }
            if ($state -ne "true") {
                $code = docker wait $running[$name] 2>&1 | ForEach-Object { "$_" }
                docker logs --tail 5 $running[$name] 2>&1 | ForEach-Object { "  ${name}: $_" }
                docker rm $running[$name] 2>&1 | Out-Null
                $running.Remove($name)
                if ($code -ne "0") {
                    throw "AFL++ stopped on $name (exit code: $code)"
                }
                return $name
            }
        }
        Start-Sleep -Seconds 10
    }
}

foreach ($name in $Target) {
    if ($running.Count -ge $Parallel) {
        $finished += Wait-OneTarget
    }
    Write-Step "Fuzzing $name for $Seconds seconds"
    $out = Join-Path $OutputDirectory $name
    New-Item -ItemType Directory -Force $out | Out-Null
    $running[$name] = docker run -d --cpus 1 `
        -v "${harness}:/harness:ro" `
        -v "$(Join-Path $root "fuzz/corpus/$name"):/corpus:ro" `
        -v "${out}:/out" `
        $Image $name $Seconds $TimeoutMilliseconds 2>&1 | ForEach-Object { "$_" } | Select-Object -Last 1
    Assert-LastExitCode "AFL++ did not start on $name"
}
while ($running.Count -gt 0) {
    $finished += Wait-OneTarget
}

$failed = @()
foreach ($name in $finished) {
    $out = Join-Path $OutputDirectory $name
    # AFL++ keeps what made the target fail in crashes, and what made it run past the timeout in hangs.
    $found = Get-ChildItem -Path (Join-Path $out "default/crashes"), (Join-Path $out "default/hangs") -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne "README.txt" }
    if (-not $found) {
        Write-Host "${name}: no failure." -ForegroundColor Green
        continue
    }

    $findings = Join-Path $root "fuzz/findings/$name"
    New-Item -ItemType Directory -Force $findings | Out-Null
    foreach ($file in $found) {
        $hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.Substring(0, 16).ToLowerInvariant()
        $kind = Split-Path $file.DirectoryName -Leaf
        Copy-Item $file.FullName (Join-Path $findings "$kind-$hash")
    }
    Write-Host "$($found.Count) failing inputs copied to fuzz/findings/$name." -ForegroundColor Red
    $failed += $name
}

Write-Step "Summary"
if ($failed.Count -gt 0) {
    Write-Host "Failures in: $($failed -join ', '). Run the replay tests of tests/Tidhold.Fuzz.Tests to see them." -ForegroundColor Red
    exit 1
}
Write-Host "No failure in $($Target.Count) targets. AFL++ output: $OutputDirectory" -ForegroundColor Green
