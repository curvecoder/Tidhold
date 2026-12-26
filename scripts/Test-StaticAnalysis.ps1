<#
.SYNOPSIS
Runs the static security analysis of Tidhold's sources with Semgrep CE and CodeQL (ADR 0057).

.DESCRIPTION
Semgrep CE runs in its Docker image on the whole repository. CodeQL builds a database of the C# sources without
compiling them and one of the interface's TypeScript, then runs its security-extended queries on both. Every result whose
rule and file are not listed in security/accepted-sast.json is printed, and the script exits with 1 when there is one.
Both tools are free. CodeQL is not installed by the script: download the bundle from github.com/github/codeql-action
releases, check its checksum, and pass the path of codeql.exe (or codeql) with -CodeQL. Outside verify.ps1.
See docs/operations/security-tests.md.
#>
[CmdletBinding()]
param (
    [string]$CodeQL = "codeql",
    [string]$SemgrepImage = "semgrep/semgrep:latest",
    [string[]]$SemgrepConfig = @("p/csharp", "p/typescript", "p/javascript", "p/secrets", "p/owasp-top-ten", "p/dockerfile"),
    [switch]$SkipSemgrep,
    [switch]$SkipCodeQL,
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# Same rule as verify.ps1 and Directory.Build.props (charter 1.1).
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT }
                 elseif ($IsLinux -or $IsMacOS) { Join-Path $HOME "Claude/Temp" }
                 else { "D:\Claude\Temp" }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $artifactsRoot ("Tidhold\sast\" + (Get-Date -Format "yyyyMMdd-HHmmss"))
}
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null

function Write-Step ($message) {
    Write-Host "`n=== $message ===" -ForegroundColor Cyan
}

# Not inside @(): Windows PowerShell 5.1 returns the list as one object, and no entry would match.
$accepted = Get-Content (Join-Path $root "security\accepted-sast.json") -Raw | ConvertFrom-Json
function Test-Accepted ($tool, $rule, $path) {
    $normalized = $path.Replace('\', '/').TrimStart('/')
    return @($accepted | Where-Object { $_.tool -eq $tool -and $_.rule -eq $rule -and $normalized.EndsWith($_.path) }).Count -gt 0
}

$open = [System.Collections.Generic.List[string]]::new()

if (-not $SkipSemgrep) {
    Write-Step "Semgrep CE"
    $configs = $SemgrepConfig | ForEach-Object { "--config"; $_ }
    # Read-only mount: the image only reads the sources. Metrics stay off so that nothing about the code leaves the machine.
    docker run --rm -v "${root}:/src:ro" -v "${OutputDirectory}:/out" -w /src $SemgrepImage `
        semgrep scan @configs --metrics=off --json --output /out/semgrep.json --exclude "**/Migrations/**" | Out-Null
    if ($LASTEXITCODE -gt 1) { throw "Semgrep stopped with exit code $LASTEXITCODE." }
    $semgrep = Get-Content (Join-Path $OutputDirectory "semgrep.json") -Raw | ConvertFrom-Json
    foreach ($result in $semgrep.results) {
        if (-not (Test-Accepted "semgrep" $result.check_id $result.path)) {
            $open.Add("semgrep  $($result.check_id)  $($result.path):$($result.start.line)")
        }
    }
    Write-Host "$(@($semgrep.results).Count) results."
}

if (-not $SkipCodeQL) {
    $analyses = @(
        @{ Language = "csharp"; Source = "src"; Suite = "codeql/csharp-queries:codeql-suites/csharp-security-extended.qls"; Mode = @("--build-mode=none") },
        @{ Language = "javascript-typescript"; Source = "web/src"; Suite = "codeql/javascript-queries:codeql-suites/javascript-security-extended.qls"; Mode = @() }
    )
    foreach ($analysis in $analyses) {
        Write-Step "CodeQL $($analysis.Language)"
        $database = Join-Path $OutputDirectory "db-$($analysis.Language)"
        $sarif = Join-Path $OutputDirectory "$($analysis.Language).sarif"
        & $CodeQL database create $database "--language=$($analysis.Language)" @($analysis.Mode) "--source-root=$($analysis.Source)" --overwrite --threads=0 --quiet
        if ($LASTEXITCODE -ne 0) { throw "CodeQL could not build the $($analysis.Language) database." }
        & $CodeQL database analyze $database $analysis.Suite --format=sarif-latest "--output=$sarif" --threads=0 --quiet
        if ($LASTEXITCODE -ne 0) { throw "CodeQL could not analyse the $($analysis.Language) database." }
        $results = @((Get-Content $sarif -Raw | ConvertFrom-Json).runs | ForEach-Object { $_.results })
        foreach ($result in $results) {
            $location = $result.locations[0].physicalLocation
            $path = "$($analysis.Source)/$($location.artifactLocation.uri)"
            if (-not (Test-Accepted "codeql" $result.ruleId $path)) {
                $open.Add("codeql   $($result.ruleId)  ${path}:$($location.region.startLine)")
            }
        }
        Write-Host "$($results.Count) results."
    }
}

Write-Step "Result"
if ($open.Count -eq 0) {
    Write-Host "No open result. Reports in $OutputDirectory." -ForegroundColor Green
    exit 0
}

$open | ForEach-Object { Write-Host $_ -ForegroundColor Yellow }
Write-Host "$($open.Count) results are neither fixed nor accepted in security/accepted-sast.json. Reports in $OutputDirectory." -ForegroundColor Red
exit 1
