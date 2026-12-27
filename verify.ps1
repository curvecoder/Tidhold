[CmdletBinding()]
param (
    [string]$ProjectKey = "Tidhold",
    [string]$SonarHostUrl = $(if ($env:SONAR_HOST_URL) { $env:SONAR_HOST_URL } else { "http://localhost:9000" }),
    [string]$SonarToken = $env:SONAR_TOKEN,
    [switch]$SkipSonar
)

$ErrorActionPreference = 'Stop'

# npm announces its new versions on the error stream, which stops this script when its output is redirected.
$env:NPM_CONFIG_UPDATE_NOTIFIER = 'false'
Set-Location $PSScriptRoot

if (-not $SonarToken -and (Test-Path "$PSScriptRoot/.sonar-token")) {
    $SonarToken = (Get-Content "$PSScriptRoot/.sonar-token" -Raw).Trim()
}

# Single place that resolves the folder of regenerable outputs (charter 1.1). Directory.Build.props and
# web/vite.config.ts apply the same rule.
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT }
                 elseif ($IsLinux -or $IsMacOS) { Join-Path $HOME "Claude/Temp" }
                 else { "D:\Claude\Temp" }
$artifacts = Join-Path $artifactsRoot "Tidhold"
$testResults = Join-Path $artifacts "TestResults"
$webCoverage = Join-Path $artifacts "web-coverage"

function Assert-NoVulnerablePackage {
    # JSON rather than text: the text is translated in the language of the machine. nuget.org alone: it holds the advisories,
    # and the private feed of the shared frameworks answers 401 to this query.
    $report = dotnet list Tidhold.slnx package --vulnerable --include-transitive --format json --source https://api.nuget.org/v3/index.json
    Assert-LastExitCode "The check of vulnerable .NET packages could not run."
    $found = ($report | Out-String | ConvertFrom-Json).projects |
        ForEach-Object { $_.frameworks } | Where-Object { $_ } |
        ForEach-Object { @($_.topLevelPackages) + @($_.transitivePackages) } | Where-Object { $_ -and $_.vulnerabilities }
    if ($found) {
        $found | ForEach-Object { Write-Host "$($_.id) $($_.resolvedVersion): $(($_.vulnerabilities | ForEach-Object { $_.advisoryurl }) -join ', ')" }
        throw "A .NET package has a known vulnerability."
    }
}

function Write-Step ($message) {
    Write-Host "`n=== $message ===" -ForegroundColor Cyan
}

function Assert-LastExitCode ($errorMessage) {
    if ($LASTEXITCODE -ne 0) {
        throw "$errorMessage (exit code: $LASTEXITCODE)"
    }
}

$sonarSkipReason = $null
if ($SkipSonar) {
    $sonarSkipReason = "-SkipSonar was passed"
}
elseif ([string]::IsNullOrWhiteSpace($SonarToken)) {
    $sonarSkipReason = "no token found in SONAR_TOKEN or .sonar-token"
}

try {
    Write-Step "0. Checking prerequisites"
    if (-not (Get-Command "node" -ErrorAction SilentlyContinue)) {
        throw "Node.js not found in PATH. It builds the interface (web/). It is not needed in production."
    }

    if (-not $sonarSkipReason) {
        $defaultJdkBin = "C:\Program Files\Microsoft\jdk-21.0.12.101-hotspot\bin"
        if (-not (Get-Command "java" -ErrorAction SilentlyContinue) -and (Test-Path "$defaultJdkBin\java.exe")) {
            $env:SONAR_JAVA_PATH = "$defaultJdkBin\java.exe"
            $env:PATH = "$defaultJdkBin;$env:PATH"
        }

        if (-not (Get-Command "java" -ErrorAction SilentlyContinue)) {
            throw "Java runtime not found in PATH. A JRE/JDK 17+ is required to run SonarScanner."
        }
    }

    Remove-Item -Path $testResults, $webCoverage -Recurse -Force -ErrorAction SilentlyContinue

    Write-Step "1/6 Restoring local .NET tools and interface packages"
    dotnet tool restore --verbosity quiet
    Assert-LastExitCode "Failed to restore local .NET tools."
    npm --prefix web ci --no-fund --no-audit
    Assert-LastExitCode "Failed to install the interface packages."

    Write-Step "2/6 Verifying formatting, types and dependencies"
    dotnet format Tidhold.slnx --verify-no-changes --verbosity minimal
    Assert-LastExitCode "Code does not comply with the formatting rules."
    npm --prefix web run check
    Assert-LastExitCode "The interface does not pass svelte-check and tsc."
    npm --prefix web audit --audit-level=moderate
    Assert-LastExitCode "An interface package has a known vulnerability."

    if ($sonarSkipReason) {
        Write-Host "SonarScanner ignoré ($sonarSkipReason)" -ForegroundColor Yellow
    }
    else {
        Write-Step "3/6 Initializing SonarScanner"
        dotnet sonarscanner begin `
            /k:"$ProjectKey" `
            /d:sonar.host.url="$SonarHostUrl" `
            /d:sonar.token="$SonarToken" `
            /d:sonar.qualitygate.wait=true `
            /d:sonar.cs.roslyn.ignoreIssues=true `
            /d:sonar.cs.opencover.reportsPaths="$testResults/*.opencover*.xml" `
            /d:sonar.cs.vstest.reportsPaths="$testResults/*.trx" `
            /d:sonar.javascript.lcov.reportPaths="$webCoverage/lcov.info" `
            /d:sonar.exclusions="**/*.ps1,**/node_modules/**,src/Tidhold.Server/wwwroot/**,src/Tidhold.Server/Data/Migrations/**" `
            /d:sonar.coverage.exclusions="**/Program.cs,**/*.ps1,tests/**,web/src/main.ts,web/src/worker/sw.ts,web/vite.config.ts,web/svelte.config.js,web/src/**/*.test.ts" `
            /d:sonar.cpd.exclusions="**/*.ps1"
        Assert-LastExitCode "Failed to initialize SonarScanner."
    }

    Write-Step "4/6 Building the interface, then the Release build with warnings as errors"
    npm --prefix web run build
    Assert-LastExitCode "The interface build failed."
    dotnet build Tidhold.slnx --configuration Release --no-incremental -warnaserror
    Assert-LastExitCode "Build failed or reported warnings."
    Assert-NoVulnerablePackage
    Push-Location web
    try {
        # Only the packages shipped in the interface block the pipeline. Build tools never reach a browser.
        npm audit --omit=dev --audit-level=low
        Assert-LastExitCode "An interface package has a known vulnerability."
    }
    finally {
        Pop-Location
    }

    Write-Step "5/6 Running interface, unit, architecture and E2E tests with coverage"
    npm --prefix web test
    Assert-LastExitCode "One or more interface tests failed."
    # Vitest writes paths relative to web/, while SonarQube resolves them from the repository root.
    $lcov = Join-Path $webCoverage "lcov.info"
    (Get-Content $lcov) -replace '^SF:(?!web[\\/])', 'SF:web/' | Set-Content $lcov -Encoding ascii
    $playwrightScript = Join-Path $artifacts "bin/Tidhold.Tests.E2E/release/playwright.ps1"
    $powerShell = if (Get-Command "pwsh" -ErrorAction SilentlyContinue) { "pwsh" } else { "powershell" }
    & $powerShell -NoProfile -ExecutionPolicy Bypass -File $playwrightScript install chromium
    Assert-LastExitCode "Failed to install Chromium for Playwright."

    # The E2E server runs in HTTPS with the .NET development certificate: the server refuses plain HTTP and the browser offers
    # passkeys only on a page without certificate error. Stopping here names the cause instead of letting every test time out.
    & dotnet dev-certs https --check --trust | Out-Null
    Assert-LastExitCode "No trusted .NET development certificate: run 'dotnet dev-certs https --trust' once, then run verify.ps1 again."
    # The documentation screenshots are written by an E2E class run by hand (DocumentationScreenshotTests): it rewrites
    # images of the repository, so the pipeline leaves it out by its trait.
    $reports = "--results-directory", $testResults, "--report-trx", "--coverlet", "--coverlet-output-format", "opencover"

    # The browser tests run alone: beside the server tests, which use every core, pages took more than 30 seconds to open.
    dotnet test --project tests/Tidhold.Tests.E2E --no-build --configuration Release @reports --filter-not-trait "Category=Documentation"
    Assert-LastExitCode "One or more browser tests failed."

    # Every other project, listed from the folders so that a new one cannot be left out.
    $modules = foreach ($project in Get-ChildItem "tests" -Directory -Filter "*.Tests") {
        $module = "$($project.Name)/release/$($project.Name).dll"
        if (-not (Test-Path (Join-Path $artifacts "bin/$module"))) { throw "The tests of $($project.Name) were not built: $module is missing." }
        $module
    }
    dotnet test --test-modules ($modules -join ";") --root-directory (Join-Path $artifacts "bin") @reports
    Assert-LastExitCode "One or more tests failed."

    if ($sonarSkipReason) {
        Write-Host "SonarScanner ignoré ($sonarSkipReason)" -ForegroundColor Yellow
        Write-Host "`n[PARTIAL] Pipeline validé SANS Quality Gate: steps 1 to 5 passed, SonarQube analysis not executed." -ForegroundColor Yellow
        exit 0
    }

    Write-Step "6/6 Uploading to SonarQube and waiting for the Quality Gate"
    dotnet sonarscanner end /d:sonar.token="$SonarToken"
    Assert-LastExitCode "SonarQube Quality Gate failed or the upload failed."

    Write-Host "`n[OK] Pipeline validé avec Quality Gate: QUALITY GATE STATUS: PASSED" -ForegroundColor Green
    exit 0
}
catch {
    Write-Host "`n[ERROR] Verification pipeline failed: $_" -ForegroundColor Red
    exit 1
}
