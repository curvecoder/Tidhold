<#
.SYNOPSIS
Runs the security test suite (ADR 0014): OWASP ZAP, Nuclei, Schemathesis (ADR 0053) and the WebDAV, CalDAV and CardDAV
fuzzer against a throwaway local instance, testssl.sh against the owner's deployed front when -TlsHost is given.

.DESCRIPTION
Publishes the server, starts it on the loopback address with a temporary data folder, seeds it with an administrator signed
in with two factors, a file, a share and a public link, runs the scanners in Docker containers and the WebDAV fuzzer of
tools/Tidhold.SecurityScan, stops the instance, deletes its data, then evaluates the reports against
security/accepted-findings.json. Exits with 1 when a finding at or above
-FailOn is not accepted. See docs/operations/security-tests.md.
#>
[CmdletBinding()]
param (
    [ValidateSet("info", "low", "medium", "high", "critical")]
    [string]$FailOn = "medium",
    [string]$TlsHost = "",
    [string]$ReportDirectory = "",
    [int]$StartTimeoutSeconds = 90,
    [int]$RequestTimeoutSeconds = 100,
    [int]$ZapMaxScanMinutes = 30,
    [string]$ZapImage = "zaproxy/zap-stable",
    [string]$NucleiImage = "projectdiscovery/nuclei",
    [string]$TestsslImage = "ghcr.io/testssl/testssl.sh:3.2",
    [string]$NucleiVolume = "tidhold-nuclei",
    [string]$SchemathesisImage = "schemathesis/schemathesis:stable",
    [int]$SchemathesisMaxExamples = 50,
    [switch]$SkipZap,
    [switch]$SkipNuclei,
    [switch]$SkipSchemathesis,
    [switch]$SkipDavFuzz,
    [int]$DavFuzzSeconds = 600,
    # Random unless given, and printed, so that a run that found something can be repeated with the same requests.
    [int]$DavFuzzSeed = (Get-Random -Minimum 0 -Maximum ([int]::MaxValue)),
    [int]$DavFuzzTimeoutSeconds = 30
)

$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 does not load this assembly, and the wait for the instance catches one of its exceptions.
Add-Type -AssemblyName System.Net.Http
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# Same rule as verify.ps1 and Directory.Build.props (charter 1.1).
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT }
                 elseif ($IsLinux -or $IsMacOS) { Join-Path $HOME "Claude/Temp" }
                 else { "D:\Claude\Temp" }
$artifacts = Join-Path $artifactsRoot "Tidhold"
if (-not $ReportDirectory) {
    $ReportDirectory = Join-Path $artifacts ("security\" + (Get-Date -Format "yyyyMMdd-HHmmss"))
}
$instanceDirectory = Join-Path $artifacts "security-instance"
$scanTool = "tools/Tidhold.SecurityScan"
$excludedRoutesFile = "security/excluded-routes.json"

function Write-Step ($message) {
    Write-Host "`n=== $message ===" -ForegroundColor Cyan
}

function Assert-LastExitCode ($errorMessage) {
    if ($LASTEXITCODE -ne 0) {
        throw "$errorMessage (exit code: $LASTEXITCODE)"
    }
}

function Get-FreePort {
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { return $listener.LocalEndpoint.Port } finally { $listener.Stop() }
}

function Wait-Ready ($url, $process, $logFile) {
    $deadline = (Get-Date).AddSeconds($StartTimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ($process.HasExited) {
            Get-Content $logFile -Tail 30 -ErrorAction SilentlyContinue | Write-Host
            throw "The test instance stopped while starting (exit code $($process.ExitCode)). Its output is in $logFile."
        }
        try {
            $response = Invoke-WebRequest -Uri "$url/health/ready" -UseBasicParsing -TimeoutSec 5
            if ($response.StatusCode -eq 200) { return }
        }
        catch [System.Net.WebException], [System.Net.Http.HttpRequestException] {
            # Not listening yet: the loop waits until the deadline.
            Write-Verbose "Waiting for the test instance: $($_.Exception.Message)"
        }
        Start-Sleep -Seconds 1
    }
    throw "The test instance did not answer $url/health/ready within $StartTimeoutSeconds seconds. Its output is in $logFile."
}

# ZAP reads its options from one string split on spaces, so no value may hold a space.
function Get-ZapOptions ($session) {
    $cookie = ($session.cookieHeader -split ';\s*') -join ';'
    $options = @(
        "-config replacer.full_list(0).description=session",
        "-config replacer.full_list(0).enabled=true",
        "-config replacer.full_list(0).matchtype=REQ_HEADER",
        "-config replacer.full_list(0).matchstr=Cookie",
        "-config replacer.full_list(0).regex=false",
        "-config replacer.full_list(0).replacement=$cookie",
        "-config replacer.full_list(1).description=antiforgery",
        "-config replacer.full_list(1).enabled=true",
        "-config replacer.full_list(1).matchtype=REQ_HEADER",
        "-config replacer.full_list(1).matchstr=$($session.antiforgeryHeader)",
        "-config replacer.full_list(1).regex=false",
        "-config replacer.full_list(1).replacement=$($session.antiforgeryToken)",
        "-config scanner.maxScanDurationInMins=$ZapMaxScanMinutes"
    )
    # The same routes are left out of the API document by the seeding. This list also keeps the baseline spiders off them.
    $excluded = @((Get-Content $excludedRoutesFile -Raw | ConvertFrom-Json).excluded | ForEach-Object { ".*" + [regex]::Escape($_.route).Replace('\{id}', '[^/]+') + ".*" })
    for ($index = 0; $index -lt $excluded.Count; $index++) {
        $options += "-config globalexcludeurl.url_list.url($index).regex=$($excluded[$index])"
        $options += "-config globalexcludeurl.url_list.url($index).description=session-$index"
        $options += "-config globalexcludeurl.url_list.url($index).enabled=true"
    }
    return $options -join ' '
}

# The scanners write their progress to stderr. Windows PowerShell 5.1 turns each such line of a native command into an
# error record when the output is redirected, which ErrorActionPreference Stop makes fatal: the scan would stop at its first
# message. The preference is lowered for this call only, and the exit code is still read by the caller.
function Invoke-Docker {
    $ErrorActionPreference = 'Continue'
    docker @args 2>&1 | ForEach-Object { "$_" }
}

function Invoke-Zap ($script, $arguments) {
    Invoke-Docker run --rm -v "${ReportDirectory}:/zap/wrk:rw" $ZapImage $script @arguments
    # 0: no alert, 1: an alert set to fail, 2: warnings. The evaluation judges them. 3 and more: ZAP itself failed.
    if ($LASTEXITCODE -gt 2) {
        throw "ZAP ($script) failed (exit code: $LASTEXITCODE)."
    }
}

# Variables of the caller's shell that would reconfigure the instance: an administrator settings file, Kestrel endpoints
# listening beyond the loopback address, or Tidhold settings pointing at real folders.
function Get-AmbientConfiguration {
    [Environment]::GetEnvironmentVariables().Keys | Where-Object { $_ -match '^(Tidhold__|TIDHOLD_|Kestrel__|ASPNETCORE_|DOTNET_URLS$|DOTNET_ENVIRONMENT$)' }
}

$server = $null
$dataDirectory = $null
$sessionFile = $null
$expectedReports = @()
$savedEnvironment = @{}
try {
    Write-Step "1/8 Checking Docker and building the server and the scan tool"
    # The WebDAV fuzzer runs on the host: a run of it alone does not need Docker.
    if ($TlsHost -or -not ($SkipZap -and $SkipNuclei -and $SkipSchemathesis)) {
        docker version --format "{{.Server.Version}}" | Out-Null
        Assert-LastExitCode "Docker is not running. Start Docker Desktop (or the Docker service), then try again."
    }
    New-Item -ItemType Directory -Force $ReportDirectory | Out-Null
    if (-not (Test-Path "web/node_modules")) {
        npm --prefix web ci --no-fund --no-audit
        Assert-LastExitCode "Failed to install the interface packages."
    }
    npm --prefix web run build
    Assert-LastExitCode "Failed to build the interface."
    Remove-Item $instanceDirectory -Recurse -Force -ErrorAction SilentlyContinue
    dotnet publish src/Tidhold.Server -c Release -o $instanceDirectory -v q -nologo
    Assert-LastExitCode "Failed to publish the server."
    dotnet build $scanTool -c Release -v q -nologo
    Assert-LastExitCode "Failed to build the scan tool."

    Write-Step "2/8 Starting a throwaway instance on the loopback address"
    $port = Get-FreePort
    $url = "https://localhost:$port"
    # Under the artifacts folder rather than the shared temporary folder: the setup code written there claims the instance.
    $dataDirectory = (New-Item -ItemType Directory -Path (Join-Path $artifacts "security-data-$port")).FullName
    $instance = @{
        ASPNETCORE_URLS = $url
        ASPNETCORE_ENVIRONMENT = "Production"
        Tidhold__Storage__DataDirectory = $dataDirectory
        Tidhold__Security__LogFile = (Join-Path $ReportDirectory "security.log")
        Tidhold__ApiDocument__Enabled = "true"
        # Raised so that the scanners are not locked out. Integration tests cover the limits themselves.
        Tidhold__RateLimiting__PermitLimit = "1000000"
        Tidhold__SignInProtection__AccountMaxFailures = "1000000"
        Tidhold__SignInProtection__AddressMaxFailures = "1000000"
    }
    foreach ($name in @(Get-AmbientConfiguration) + @($instance.Keys)) {
        if (-not $savedEnvironment.ContainsKey($name)) {
            $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
        }
        [Environment]::SetEnvironmentVariable($name, $instance[$name])
    }
    $logFile = Join-Path $ReportDirectory "server.log"
    $server = Start-Process dotnet -ArgumentList "Tidhold.Server.dll" -WorkingDirectory $instanceDirectory -PassThru -NoNewWindow `
        -RedirectStandardOutput $logFile -RedirectStandardError (Join-Path $ReportDirectory "server-errors.log")
    Wait-Ready $url $server $logFile

    Write-Step "3/8 Seeding the instance"
    dotnet run --project $scanTool -c Release --no-build --no-launch-profile -- seed --url $url --data $dataDirectory --output $ReportDirectory --timeout $RequestTimeoutSeconds --excluded $excludedRoutesFile
    Assert-LastExitCode "Failed to seed the test instance."
    $sessionFile = Join-Path $ReportDirectory "session.json"
    $session = Get-Content $sessionFile -Raw | ConvertFrom-Json
    $expectedReports = @()
    # Containers reach the host loopback through this name (Docker Desktop, or --add-host on Linux).
    $target = "https://host.docker.internal:$port"

    Write-Step "4/8 OWASP ZAP"
    if ($SkipZap) {
        Write-Host "Skipped (-SkipZap)." -ForegroundColor Yellow
    }
    else {
        $zapOptions = Get-ZapOptions $session
        Invoke-Zap "zap-api-scan.py" @("-t", "/zap/wrk/openapi.json", "-f", "openapi", "-O", $target, "-J", "zap-api.json", "-r", "zap-api.html", "-I", "-z", $zapOptions)
        Invoke-Zap "zap-baseline.py" @("-t", "$target/", "-J", "zap-baseline.json", "-r", "zap-baseline.html", "-I", "-z", $zapOptions)
        Invoke-Zap "zap-baseline.py" @("-t", "$target$($session.publicLinkPath)", "-J", "zap-public.json", "-r", "zap-public.html", "-I")
        $expectedReports += "zap-api.json", "zap-baseline.json", "zap-public.json"
    }

    Write-Step "5/8 Nuclei"
    if ($SkipNuclei) {
        Write-Host "Skipped (-SkipNuclei)." -ForegroundColor Yellow
    }
    else {
        # -ni: no interaction server, so nothing leaves the machine. Templates are kept in a volume between runs.
        # -nmhe: after 30 timeouts Nuclei gives a server up, ends well and reports nothing. Some of its malformed requests
        # never get an answer by design. Its messages stay visible, so that a scan cut short can be seen.
        Invoke-Docker run --rm -v "${NucleiVolume}:/root" -v "${ReportDirectory}:/out" $NucleiImage `
            -u "$target/" -u "$target$($session.publicLinkPath)" -etags dos -ni -nmhe -stats -stats-interval 30 -jle /out/nuclei.jsonl
        Assert-LastExitCode "Nuclei failed."
        $expectedReports += "nuclei.jsonl"
    }

    Write-Step "6/8 Schemathesis"
    if ($SkipSchemathesis) {
        Write-Host "Skipped (-SkipSchemathesis)." -ForegroundColor Yellow
    }
    else {
        # Generates requests from the API document, valid and invalid, signed in as the seeded administrator. The checks
        # that judge the answers are read by the evaluation from the JUnit report. Its exit code only says a check failed.
        # WebDAV routes are left out: the document gives their path without its parameters, and the WebDAV fuzzer, litmus and
        # the integration tests cover them.
        Invoke-Docker run --rm -v "${ReportDirectory}:/out" $SchemathesisImage run /out/openapi.json --url $target --exclude-path-regex "^/dav" `
            -H "Cookie: $($session.cookieHeader)" -H "$($session.antiforgeryHeader): $($session.antiforgeryToken)" `
            --checks all --max-examples $SchemathesisMaxExamples --request-timeout $RequestTimeoutSeconds --tls-verify false `
            --report junit --report-junit-path /out/schemathesis.xml
        if (-not (Test-Path (Join-Path $ReportDirectory "schemathesis.xml"))) {
            throw "Schemathesis wrote no report (exit code: $LASTEXITCODE)."
        }
        $expectedReports += "schemathesis.xml"
    }

    Write-Step "7/8 WebDAV protocol fuzzing"
    if ($SkipDavFuzz) {
        Write-Host "Skipped (-SkipDavFuzz)." -ForegroundColor Yellow
    }
    else {
        # Generated WebDAV, CalDAV and CardDAV requests signed in with app passwords, from the host: the instance listens on
        # the loopback address. Fails the evaluation on server errors, hangs, a file read through an XML entity, an instance
        # that stopped answering, or anything written outside the account.
        Write-Host "Seed: $DavFuzzSeed (give -DavFuzzSeed $DavFuzzSeed to send the same requests again)."
        dotnet run --project $scanTool -c Release --no-build --no-launch-profile -- dav-fuzz --url $url --session $sessionFile --data $dataDirectory `
            --output $ReportDirectory --seconds $DavFuzzSeconds --seed $DavFuzzSeed --timeout $DavFuzzTimeoutSeconds
        Assert-LastExitCode "The WebDAV fuzzer could not run"
        $expectedReports += "dav-fuzz.json"
    }

    Write-Step "8/8 testssl.sh"
    if ($TlsHost) {
        # "local" tests the throwaway instance itself, which checks the plumbing and Kestrel's own TLS defaults.
        $tlsTarget = if ($TlsHost -eq "local") { "host.docker.internal:$port" } else { $TlsHost }
        Invoke-Docker run --rm -v "${ReportDirectory}:/out" $TestsslImage --quiet --color 0 --warnings off --jsonfile /out/testssl.json $tlsTarget
        # testssl.sh exits with the number of findings it rated. Only a failure to run is an error here.
        if ($LASTEXITCODE -ge 245) {
            throw "testssl.sh failed (exit code: $LASTEXITCODE)."
        }
        $expectedReports += "testssl.json"
    }
    else {
        Write-Host "Skipped: give -TlsHost <your domain> to test the TLS of the deployed front." -ForegroundColor Yellow
    }

    # A scan that lost its session tested only the sign-in wall, and an excluded route reached anyway may have written
    # outside the data folder: both make the run worthless, so they stop it before the evaluation.
    dotnet run --project $scanTool -c Release --no-build --no-launch-profile -- check --url $url --session $sessionFile --data $dataDirectory --timeout $RequestTimeoutSeconds
    Assert-LastExitCode "The scans did not stay in bounds"
}
finally {
    if ($server -and -not $server.HasExited) {
        Stop-Process -Id $server.Id
        $server.WaitForExit()
    }
    foreach ($name in $savedEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name])
    }
    if ($dataDirectory -and (Test-Path $dataDirectory)) {
        Remove-Item $dataDirectory -Recurse -Force
    }
    # The report folder is kept. The scanner's session cookie, anti-forgery token and password are not, although they died
    # with the instance.
    if ($sessionFile -and (Test-Path $sessionFile)) {
        Remove-Item $sessionFile
    }
}

Write-Step "Evaluation"
dotnet run --project $scanTool -c Release --no-build --no-launch-profile -- evaluate --reports $ReportDirectory --accepted security/accepted-findings.json --fail-on $FailOn @(if ($expectedReports) { "--expected"; $expectedReports -join ',' })
$result = $LASTEXITCODE
Write-Host "`nReports: $ReportDirectory"
exit $result
