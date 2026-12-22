<#
.SYNOPSIS
Tests the WebDAV of Tidhold with a real client, rclone, against a throwaway server container. Outside verify.ps1. See
docs/operations/security-tests.md.

.DESCRIPTION
1. Publishes the server for linux-x64 (skipped with -SkipPublish) and starts it in a container limited to -Cpus processors
   and -MemoryMegabytes of memory, on a private Docker network. The container runs the image of tests/load/server that
   scripts/Test-Load.ps1 already built (tidhold-load-server), with the publication mounted over its server folder. Nothing
   is built or downloaded.
2. Creates an administrator, a folder with a file in it, a file outside the folder, and two app passwords: one for the whole
   account and one limited to the folder (ADR 0044). Every credential is generated for the run and never printed.
3. Runs rclone, from the image rclone/rclone, in a second container on the same network and checks that:
   a file is uploaded, listed, read, renamed and deleted and reaches the trash, and a large file round-trips with the same
   SHA-256, that the limited password sees only its folder and cannot reach anything outside it or the shares, that a write
   with the entity tag of an older version is refused with 412 and keeps the newer content while one with the current tag
   succeeds (by hand and through rclone), and that the limited password stops working once its folder is deleted.
4. Removes both containers, the volume and the network, even when a check fails.

The script ends with exit code 1 when a check fails. The log and the results are written to
<ARTIFACTS_ROOT>\Tidhold\webdav-client.
#>
[CmdletBinding()]
param (
    [double]$Cpus = 1,
    [int]$MemoryMegabytes = 512,
    [double]$ClientCpus = 0.5,
    [int]$ClientMemoryMegabytes = 256,
    [int]$LargeFileMegabytes = 50,
    [int]$SmallFileBytes = 100000,
    [int]$HostPort = 0,
    [switch]$SkipPublish,
    [string]$OutputRoot = "",
    [string]$Instance = "tidhold-webdav",
    [string]$Subnet = "172.31.251.0/24",
    # Image that already holds the runtime of the server: built by scripts/Test-Load.ps1 from tests/load/server/Dockerfile.
    [string]$ServerImage = "tidhold-load-server",
    [string]$RcloneImage = "rclone/rclone:latest",
    [int]$StartTimeoutSeconds = 120,
    [int]$CommandTimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# Same rule as verify.ps1 and Directory.Build.props (charter 1.1).
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT }
                 elseif ($IsLinux -or $IsMacOS) { Join-Path $HOME "Claude/Temp" }
                 else { "D:\Claude\Temp" }
if (-not $OutputRoot) { $OutputRoot = Join-Path $artifactsRoot "Tidhold\webdav-client" }
$publishDirectory = Join-Path $OutputRoot "publish"
$serverFolder = Join-Path $publishDirectory "server"
$logFile = Join-Path $OutputRoot "run.log"
$resultsFile = Join-Path $OutputRoot "results.json"

$serverName = "$Instance-server"
$clientName = "$Instance-rclone"
$networkName = $Instance
$volumeName = "$Instance-data"

Add-Type -AssemblyName System.Net.Http

# Values to keep out of the log and the console: every password of the run, in clear and obscured.
$script:secrets = New-Object System.Collections.Generic.List[string]
$script:results = New-Object System.Collections.Generic.List[object]
$script:cookies = @{}
$script:xsrf = ""
$script:baseUrl = ""
$script:forwardedFor = "10.80.0.1"

function Write-Log ([string]$Message, [string]$Color = "") {
    $text = $Message
    foreach ($secret in $script:secrets) {
        if ($secret) { $text = $text.Replace($secret, "***") }
    }
    Add-Content -Path $logFile -Value $text -Encoding UTF8
    if ($Color) { Write-Host $text -ForegroundColor $Color } else { Write-Host $text }
}

function Write-Step ([string]$Message) {
    Write-Log "`n=== $Message ===" "Cyan"
}

function Add-Secret ([string]$Value) {
    if ($Value -and -not $script:secrets.Contains($Value)) { $script:secrets.Add($Value) }
}

function New-Secret {
    $bytes = New-Object byte[] 18
    $generator = [Security.Cryptography.RandomNumberGenerator]::Create()
    $generator.GetBytes($bytes)
    $generator.Dispose()
    $text = ([BitConverter]::ToString($bytes)).Replace("-", "").ToLowerInvariant()
    Add-Secret $text
    return $text
}

function Assert-Check ([string]$Name, [bool]$Passed, [string]$Detail = "") {
    $script:results.Add([pscustomobject]@{ check = $Name; passed = $Passed; detail = $Detail })
    if ($Passed) { Write-Log "  PASS  $Name" "Green" }
    else { Write-Log "  FAIL  $Name  $Detail" "Red" }
}

# Quotes one argument the way the Windows runtime reads it back, so that arguments holding double quotes (an If-Match
# value) reach the native command unchanged. Windows PowerShell 5.1 does not do it.
function ConvertTo-Argument ([string]$Value) {
    if ($Value -eq "") { return '""' }
    if ($Value -notmatch '[\s"]') { return $Value }
    $escaped = $Value -replace '(\\*)"', '$1$1\"'
    $escaped = $escaped -replace '(\\+)$', '$1$1'
    return '"' + $escaped + '"'
}

function Invoke-Native ([string[]]$Arguments, [string]$File = "docker", [int]$TimeoutSeconds = 0) {
    if ($TimeoutSeconds -le 0) { $TimeoutSeconds = $CommandTimeoutSeconds }
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $File
    $info.Arguments = ($Arguments | ForEach-Object { ConvertTo-Argument $_ }) -join " "
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::Start($info)
    $output = $process.StandardOutput.ReadToEndAsync()
    $errors = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill()
        throw "The command '$File $($Arguments[0..1] -join ' ')' did not end within $TimeoutSeconds seconds."
    }
    $process.WaitForExit()
    return [pscustomobject]@{ Code = $process.ExitCode; Output = $output.Result; Errors = $errors.Result }
}

function Invoke-Docker ([string[]]$Arguments, [string]$What) {
    $result = Invoke-Native $Arguments
    if ($result.Code -ne 0) { throw "$What failed (exit code $($result.Code)): $($result.Errors.Trim())" }
    return $result.Output
}

# ---------------------------------------------------------------------------------------------------------------------
# HTTP from this machine to the published port: the API of the interface, and raw WebDAV requests.

$handler = New-Object System.Net.Http.HttpClientHandler
$handler.UseCookies = $false
$handler.AllowAutoRedirect = $false
$handler.UseProxy = $false
$script:http = New-Object System.Net.Http.HttpClient($handler)
$script:http.Timeout = [TimeSpan]::FromMinutes(10)

function Send-Http ([string]$Method, [string]$Url, [hashtable]$Headers = @{}, $Body = $null, [string]$ContentType = "") {
    $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::new($Method), $Url)
    if ($null -ne $Body) {
        if ($Body -is [string]) { $request.Content = New-Object System.Net.Http.StringContent($Body, [Text.Encoding]::UTF8) }
        else { $request.Content = New-Object System.Net.Http.ByteArrayContent(, [byte[]]$Body) }
        if ($ContentType) {
            $request.Content.Headers.Remove("Content-Type") | Out-Null
            $request.Content.Headers.TryAddWithoutValidation("Content-Type", $ContentType) | Out-Null
        }
    }
    foreach ($name in $Headers.Keys) { $request.Headers.TryAddWithoutValidation($name, [string]$Headers[$name]) | Out-Null }
    $response = $script:http.SendAsync($request).GetAwaiter().GetResult()
    $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    $etag = $null
    $values = $null
    if ($response.Headers.TryGetValues("ETag", [ref]$values)) { $etag = ($values | Select-Object -First 1) }
    $cookies = New-Object System.Collections.Generic.List[string]
    $values = $null
    if ($response.Headers.TryGetValues("Set-Cookie", [ref]$values)) { foreach ($value in $values) { $cookies.Add($value) } }
    $result = [pscustomobject]@{ Status = [int]$response.StatusCode; Text = [Text.Encoding]::UTF8.GetString($bytes); Bytes = $bytes; ETag = $etag; SetCookies = $cookies }
    $response.Dispose()
    $request.Dispose()
    return $result
}

function Invoke-Api ([string]$Method, [string]$Path, $Json = $null, $Body = $null, [string]$ContentType = "") {
    # This script plays the reverse proxy of a real installation: it says the request came over HTTPS and from which client.
    $headers = @{ "X-Forwarded-Proto" = "https"; "X-Forwarded-For" = $script:forwardedFor; "Accept" = "application/json" }
    if ($script:cookies.Count -gt 0) { $headers["Cookie"] = ($script:cookies.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join "; " }
    if ($script:xsrf) { $headers["X-XSRF-TOKEN"] = $script:xsrf }
    if ($null -ne $Json) { $Body = $Json | ConvertTo-Json -Compress -Depth 5; $ContentType = "application/json" }
    $response = Send-Http $Method "$($script:baseUrl)$Path" $headers $Body $ContentType
    foreach ($cookie in $response.SetCookies) {
        $pair = ($cookie -split ";")[0]
        $split = $pair.IndexOf("=")
        if ($split -lt 1) { continue }
        $name = $pair.Substring(0, $split)
        $value = $pair.Substring($split + 1)
        if ($value) { $script:cookies[$name] = $value } else { $script:cookies.Remove($name) }
    }
    return $response
}

function Assert-Api ($Response, [int[]]$Expected, [string]$What) {
    if ($Expected -notcontains $Response.Status) {
        $body = $Response.Text
        if ($body.Length -gt 300) { $body = $body.Substring(0, 300) }
        throw "$What answered $($Response.Status): $body"
    }
}

function Update-State {
    $response = Invoke-Api "GET" "/api/auth/state"
    Assert-Api $response @(200) "GET /api/auth/state"
    $script:xsrf = ($response.Text | ConvertFrom-Json).antiforgeryToken
}

function Get-BasicHeader ([string]$UserName, [string]$Password) {
    $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("${UserName}:${Password}"))
    return @{ "Authorization" = "Basic $encoded" }
}

# A WebDAV request straight to the server, with an app password and without any proxy header.
function Invoke-Dav ([string]$Method, [string]$Path, [string]$Password, [hashtable]$Headers = @{}, $Body = $null) {
    $all = @{} + (Get-BasicHeader $script:userName $Password) + $Headers
    return Send-Http $Method "$($script:baseUrl)$Path" $all $Body "application/octet-stream"
}

# ---------------------------------------------------------------------------------------------------------------------
# rclone, in its container on the private network

function Invoke-Rclone ([string]$Remote, [string[]]$Arguments, [int]$TimeoutSeconds = 0) {
    $address = switch ($Remote) {
        "full"    { @{ Url = "http://${serverName}:5000/dav/"; Pass = $script:fullObscured } }
        "limited" { @{ Url = "http://${serverName}:5000/dav/"; Pass = $script:limitedObscured } }
        "shares"  { @{ Url = "http://${serverName}:5000/dav-shares/"; Pass = $script:limitedObscured } }
        "sharesfull" { @{ Url = "http://${serverName}:5000/dav-shares/"; Pass = $script:fullObscured } }
        default   { throw "Unknown remote $Remote" }
    }
    # The remote is given as flags of the webdav backend through their environment variables, so that the obscured
    # password stays out of the command line of rclone inside the container.
    $docker = @("exec",
        "-e", "RCLONE_WEBDAV_URL=$($address.Url)", "-e", "RCLONE_WEBDAV_VENDOR=other",
        "-e", "RCLONE_WEBDAV_USER=$($script:userName)", "-e", "RCLONE_WEBDAV_PASS=$($address.Pass)",
        $clientName, "rclone") + $Arguments
    $result = Invoke-Native $docker "docker" $TimeoutSeconds
    return $result
}

function Invoke-ClientShell ([string]$Remote, [string]$Script) {
    $address = switch ($Remote) {
        "full"    { @{ Url = "http://${serverName}:5000/dav/"; Pass = $script:fullObscured } }
        "limited" { @{ Url = "http://${serverName}:5000/dav/"; Pass = $script:limitedObscured } }
        default   { throw "Unknown remote $Remote" }
    }
    return Invoke-Native @("exec",
        "-e", "RCLONE_WEBDAV_URL=$($address.Url)", "-e", "RCLONE_WEBDAV_VENDOR=other",
        "-e", "RCLONE_WEBDAV_USER=$($script:userName)", "-e", "RCLONE_WEBDAV_PASS=$($address.Pass)",
        $clientName, "sh", "-c", $Script)
}

function Get-RcloneListing ([string]$Remote, [string]$Path = "") {
    $result = Invoke-Rclone $Remote @("lsjson", ":webdav:$Path")
    if ($result.Code -ne 0) { return $null }
    return @($result.Output | ConvertFrom-Json)
}

function Get-Sha256 ([string]$Script) {
    $result = Invoke-ClientShell "full" $Script
    if ($result.Code -ne 0) { throw "Reading a SHA-256 failed: $($result.Errors.Trim())" }
    return ($result.Output.Trim() -split "\s+")[0]
}

# The lines of an rclone log that tell what it sent and what the server answered, without the credentials.
function Select-DumpLines ([string]$Text, [string]$SaveAs = "") {
    if ($SaveAs) {
        $safe = @($Text -split "`r?`n" | Where-Object { $_ -notmatch '^\s*Authorization:' })
        Set-Content -Path (Join-Path $OutputRoot $SaveAs) -Value $safe -Encoding UTF8
    }
    $keep = '^(PUT|GET|HEAD|PROPFIND|MOVE|DELETE|MKCOL|COPY) /|^HTTP/|^If-Match:|^If-None-Match:|^ETag:|^Overwrite:|^Content-Length:|^Attempt \d'
    $prefix = '^\d{4}/\d\d/\d\d \d\d:\d\d:\d\d \w+\s*: '
    return @($Text -split "`r?`n" | ForEach-Object { ($_ -replace $prefix, '').Trim() } | Where-Object { $_ -match $keep })
}

# ---------------------------------------------------------------------------------------------------------------------
# Setup and clean-up

function Remove-Environment {
    foreach ($name in @($clientName, $serverName)) { Invoke-Native @("rm", "-f", "-v", $name) | Out-Null }
    Invoke-Native @("network", "rm", $networkName) | Out-Null
    Invoke-Native @("volume", "rm", "-f", $volumeName) | Out-Null
}

function Get-FreePort {
    $listener = New-Object System.Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { return $listener.LocalEndpoint.Port } finally { $listener.Stop() }
}

function Publish-Server {
    if ($SkipPublish -and (Test-Path (Join-Path $serverFolder "Tidhold.Server"))) { Write-Log "Publication kept ($serverFolder)."; return }
    Write-Step "Publishing the server for linux-x64"
    if (Test-Path $serverFolder) { Remove-Item -Recurse -Force $serverFolder }
    dotnet publish src/Tidhold.Server/Tidhold.Server.csproj -c Release -r linux-x64 --self-contained -o $serverFolder -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Publishing the server failed." }
}

function Start-Environment {
    Write-Step "Starting the server ($Cpus processors, $MemoryMegabytes MB) and rclone ($ClientCpus processors, $ClientMemoryMegabytes MB)"
    foreach ($image in @($ServerImage, $RcloneImage)) {
        Invoke-Docker @("image", "inspect", "--format", "{{.Id}}", $image) "The image $image is not on this machine. This script downloads nothing: image" | Out-Null
    }
    Remove-Environment
    if ($HostPort -le 0) { $script:port = Get-FreePort } else { $script:port = $HostPort }
    $script:baseUrl = "http://127.0.0.1:$($script:port)"
    Invoke-Docker @("network", "create", "--subnet", $Subnet, $networkName) "Creating the network" | Out-Null
    Invoke-Docker @("volume", "create", $volumeName) "Creating the data volume" | Out-Null
    Invoke-Docker @("run", "-d", "--name", $serverName, "--network", $networkName,
        "-p", "127.0.0.1:$($script:port):5000",
        "--cpus", "$Cpus", "--memory", "${MemoryMegabytes}m", "--memory-swap", "${MemoryMegabytes}m",
        "-v", "${volumeName}:/var/lib/tidhold",
        "-v", "${serverFolder}:/opt/tidhold/server:ro",
        "-e", "Tidhold__RateLimiting__PermitLimit=1000000",
        "-e", "Tidhold__ReverseProxy__KnownNetworks__0=$Subnet",
        $ServerImage) "Starting the server" | Out-Null
    Invoke-Docker @("run", "-d", "--name", $clientName, "--network", $networkName,
        "--cpus", "$ClientCpus", "--memory", "${ClientMemoryMegabytes}m", "--memory-swap", "${ClientMemoryMegabytes}m",
        "--entrypoint", "sleep", $RcloneImage, "7200") "Starting rclone" | Out-Null

    $deadline = (Get-Date).AddSeconds($StartTimeoutSeconds)
    while ($true) {
        $running = (Invoke-Docker @("inspect", "-f", "{{.State.Running}}", $serverName) "Inspecting the server").Trim()
        if ($running -ne "true") { throw "The server container stopped while starting. Its output: docker logs $serverName" }
        if ((Invoke-Native @("exec", $serverName, "curl", "-fsS", "-o", "/dev/null", "http://127.0.0.1:5000/health/ready")).Code -eq 0) { break }
        if ((Get-Date) -gt $deadline) { throw "The server did not answer /health/ready within $StartTimeoutSeconds seconds." }
        Start-Sleep -Seconds 1
    }
    $version = (Invoke-Docker @("exec", $clientName, "rclone", "version") "rclone version").Split("`n")[0].Trim()
    Write-Log "Server ready on $($script:baseUrl). Client: $version."
}

function Initialize-Account {
    Write-Step "Creating the account, the folder and the app passwords"
    $script:userName = "webdavtester"
    $accountPassword = (New-Secret) + "-Lq7-wd"
    Add-Secret $accountPassword
    $setupCode = (Invoke-Docker @("exec", $serverName, "cat", "/var/lib/tidhold/setup-code") "Reading the setup code").Trim()
    Add-Secret $setupCode

    Update-State
    Assert-Api (Invoke-Api "POST" "/api/setup" @{ setupCode = $setupCode; userName = $script:userName; displayName = "WebDAV client test"; password = $accountPassword }) @(200, 201, 204) "POST /api/setup"
    Update-State
    Assert-Api (Invoke-Api "POST" "/api/auth/sign-in" @{ userName = $script:userName; password = $accountPassword; rememberMe = $false }) @(200) "POST /api/auth/sign-in"
    Update-State

    Assert-Api (Invoke-Api "POST" "/api/files/folders" @{ path = "Phone" }) @(200, 201) "Creating the folder"
    $script:outsideText = "outside-" + (New-Secret)
    $script:insideText = "inside-" + (New-Secret)
    Assert-Api (Invoke-Api "PUT" "/api/files/content?path=Secret.txt&overwrite=true" -Body $script:outsideText -ContentType "application/octet-stream") @(200, 201) "Uploading Secret.txt"
    Assert-Api (Invoke-Api "PUT" "/api/files/content?path=Phone%2Finside.txt&overwrite=true" -Body $script:insideText -ContentType "application/octet-stream") @(200, 201) "Uploading Phone/inside.txt"

    $full = Invoke-Api "POST" "/api/account/app-passwords" @{ name = "rclone full"; currentPassword = $accountPassword }
    Assert-Api $full @(201) "Creating the full app password"
    $script:fullPassword = ($full.Text | ConvertFrom-Json).password
    Add-Secret $script:fullPassword
    $limited = Invoke-Api "POST" "/api/account/app-passwords" @{ name = "rclone Phone"; currentPassword = $accountPassword; folder = "Phone" }
    Assert-Api $limited @(201) "Creating the limited app password"
    $script:limitedPassword = ($limited.Text | ConvertFrom-Json).password
    Add-Secret $script:limitedPassword

    foreach ($name in @("full", "limited")) {
        $plain = if ($name -eq "full") { $script:fullPassword } else { $script:limitedPassword }
        $obscured = (Invoke-Docker @("exec", $clientName, "rclone", "obscure", $plain) "rclone obscure").Trim()
        Add-Secret $obscured
        if ($name -eq "full") { $script:fullObscured = $obscured } else { $script:limitedObscured = $obscured }
    }
    Write-Log "Account, folder 'Phone' and two app passwords (whole account, folder Phone) created."
}

# ---------------------------------------------------------------------------------------------------------------------
# The checks

function Test-BasicOperations {
    Write-Step "1. Upload, list, read, rename and delete with rclone"
    $make = Invoke-ClientShell "full" "head -c $SmallFileBytes /dev/urandom > /tmp/small.bin && sha256sum /tmp/small.bin"
    $expected = ($make.Output.Trim() -split "\s+")[0]
    $copy = Invoke-Rclone "full" @("copyto", "/tmp/small.bin", ":webdav:small.bin")
    Assert-Check "copyto uploads a file" ($copy.Code -eq 0) $copy.Errors.Trim()

    $listing = Get-RcloneListing "full"
    $entry = @($listing | Where-Object { $_.Name -eq "small.bin" })
    Assert-Check "lsjson lists the file with its size" ($entry.Count -eq 1 -and $entry[0].Size -eq $SmallFileBytes -and -not $entry[0].IsDir) "listing: $(($listing | ForEach-Object { $_.Name }) -join ', ')"

    $read = Invoke-ClientShell "full" "rclone cat :webdav:small.bin | sha256sum"
    Assert-Check "cat returns the same bytes" ($read.Code -eq 0 -and ($read.Output.Trim() -split "\s+")[0] -eq $expected) $read.Errors.Trim()

    $move = Invoke-Rclone "full" @("moveto", ":webdav:small.bin", ":webdav:renamed.bin")
    $listing = Get-RcloneListing "full"
    $names = @($listing | ForEach-Object { $_.Name })
    Assert-Check "moveto renames the file" ($move.Code -eq 0 -and $names -contains "renamed.bin" -and $names -notcontains "small.bin") "listing: $($names -join ', ')"
    $read = Invoke-ClientShell "full" "rclone cat :webdav:renamed.bin | sha256sum"
    Assert-Check "the renamed file keeps its bytes" ($read.Code -eq 0 -and ($read.Output.Trim() -split "\s+")[0] -eq $expected) $read.Errors.Trim()

    $delete = Invoke-Rclone "full" @("deletefile", ":webdav:renamed.bin")
    $names = @((Get-RcloneListing "full") | ForEach-Object { $_.Name })
    Assert-Check "deletefile deletes the file" ($delete.Code -eq 0 -and $names -notcontains "renamed.bin") "listing: $($names -join ', ')"
    $trash = Invoke-Api "GET" "/api/trash"
    $trashed = $false
    if ($trash.Status -eq 200) { $trashed = @(($trash.Text | ConvertFrom-Json).items | Where-Object { $_.name -eq "renamed.bin" }).Count -ge 1 }
    Assert-Check "the deleted file reaches the trash" $trashed "GET /api/trash answered $($trash.Status)"
}

function Test-LargeFile {
    Write-Step "2. A file of $LargeFileMegabytes MB round-trips"
    $make = Invoke-ClientShell "full" "head -c $($LargeFileMegabytes * 1024 * 1024) /dev/urandom > /tmp/big.bin && sha256sum /tmp/big.bin"
    $expected = ($make.Output.Trim() -split "\s+")[0]
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $up = Invoke-Rclone "full" @("copyto", "/tmp/big.bin", ":webdav:big.bin")
    $upSeconds = [Math]::Round($timer.Elapsed.TotalSeconds, 1)
    Assert-Check "the large file uploads" ($up.Code -eq 0) $up.Errors.Trim()
    $stats = (Invoke-Native @("stats", "--no-stream", "--format", "{{.MemUsage}}", $serverName)).Output.Trim()
    Write-Log "  Upload took $upSeconds s. Server memory right after: $stats."

    $entry = @((Get-RcloneListing "full") | Where-Object { $_.Name -eq "big.bin" })
    Assert-Check "lsjson gives the size of the large file" ($entry.Count -eq 1 -and $entry[0].Size -eq ($LargeFileMegabytes * 1024 * 1024)) ""

    $timer.Restart()
    $down = Invoke-Rclone "full" @("copyto", ":webdav:big.bin", "/tmp/big.back")
    $downSeconds = [Math]::Round($timer.Elapsed.TotalSeconds, 1)
    $actual = Get-Sha256 "sha256sum /tmp/big.back"
    Assert-Check "the downloaded file has the same SHA-256" ($down.Code -eq 0 -and $actual -eq $expected) "download took $downSeconds s"
    $check = Invoke-Rclone "full" @("check", "--download", "--one-way", "/tmp", ":webdav:", "--include", "big.bin")
    Assert-Check "rclone check --download finds no difference" ($check.Code -eq 0) $check.Errors.Trim()
    $delete = Invoke-Rclone "full" @("deletefile", ":webdav:big.bin")
    Assert-Check "the large file is deleted" ($delete.Code -eq 0) $delete.Errors.Trim()
}

function Test-FolderLimit {
    Write-Step "3. The folder-limited password"
    $fullNames = @((Get-RcloneListing "full") | ForEach-Object { $_.Name })
    Assert-Check "the full password sees the folder and the file outside it" ($fullNames -contains "Phone" -and $fullNames -contains "Secret.txt") "listing: $($fullNames -join ', ')"

    $limited = Invoke-Rclone "limited" @("lsf", ":webdav:")
    $names = @($limited.Output -split "`r?`n" | Where-Object { $_ })
    Assert-Check "lsf at the root shows only the content of the folder" ($limited.Code -eq 0 -and $names.Count -eq 1 -and $names[0] -eq "inside.txt") "output: $($names -join ', ')"
    $read = Invoke-Rclone "limited" @("cat", ":webdav:inside.txt")
    Assert-Check "the limited password reads a file of its folder" ($read.Code -eq 0 -and $read.Output -eq $script:insideText) $read.Errors.Trim()

    $write = Invoke-ClientShell "limited" "echo from-rclone > /tmp/note.txt && rclone copyto /tmp/note.txt :webdav:note.txt"
    $inside = Invoke-Api "GET" "/api/files/list?path=Phone"
    Assert-Check "a file written at its root lands in the folder" ($write.Code -eq 0 -and $inside.Text -match '"note.txt"') $write.Errors.Trim()
    $root = Invoke-Api "GET" "/api/files/list?path="
    Assert-Check "and not at the top of the account" ($root.Status -eq 200 -and $root.Text -notmatch '"note.txt"') "GET /api/files/list answered $($root.Status)"

    $up = Invoke-Rclone "limited" @("lsf", ":webdav:../")
    $upNames = @($up.Output -split "`r?`n" | Where-Object { $_ })
    Assert-Check "rclone cannot climb out with ../" ($up.Code -ne 0 -or ($upNames -notcontains "Secret.txt" -and $upNames -notcontains "Phone/")) "exit $($up.Code), output: $($upNames -join ', ')"
    $outside = Invoke-Rclone "limited" @("cat", ":webdav:../Secret.txt")
    Assert-Check "rclone cannot read a file outside the folder" ($outside.Output -notmatch [regex]::Escape($script:outsideText)) "exit $($outside.Code)"
    $direct = Invoke-Rclone "limited" @("cat", ":webdav:Secret.txt")
    Assert-Check "a file outside the folder is not found by name" ($direct.Code -ne 0 -and $direct.Output -notmatch [regex]::Escape($script:outsideText)) "exit $($direct.Code)"

    foreach ($probe in @("/dav/%2e%2e/Secret.txt", "/dav/..%2fSecret.txt", "/dav/%2e%2e%2fSecret.txt", "/dav/Phone/../Secret.txt")) {
        $raw = Invoke-Dav "GET" $probe $script:limitedPassword
        Assert-Check "GET $probe is refused" ($raw.Status -ne 200 -and $raw.Text -notmatch [regex]::Escape($script:outsideText)) "answered $($raw.Status)"
    }

    $shares = Invoke-Rclone "shares" @("lsd", ":webdav:")
    Assert-Check "rclone cannot list /dav-shares/ with the limited password" ($shares.Code -ne 0) "output: $($shares.Output.Trim())"
    $rawShares = Invoke-Dav "PROPFIND" "/dav-shares/" $script:limitedPassword @{ "Depth" = "1" }
    $controlShares = Invoke-Dav "PROPFIND" "/dav-shares/" $script:fullPassword @{ "Depth" = "1" }
    Assert-Check "/dav-shares/ answers 404 to the limited password and 207 to the full one" ($rawShares.Status -eq 404 -and $controlShares.Status -eq 207) "limited $($rawShares.Status), full $($controlShares.Status)"
    $sharesFull = Invoke-Rclone "sharesfull" @("lsd", ":webdav:")
    Assert-Check "rclone lists /dav-shares/ with the full password" ($sharesFull.Code -eq 0) $sharesFull.Errors.Trim()
}

function Test-EntityTags {
    Write-Step "4. Entity tags and conditional writes"
    $v1 = "version one"
    $v2 = "version two, rewritten by rclone and longer"
    $v3 = "version three written by hand with the current tag"
    Assert-Api (Invoke-Dav "PUT" "/dav/conflict.txt" $script:fullPassword @{} $v1) @(200, 201, 204) "Creating conflict.txt"
    $first = Invoke-Dav "HEAD" "/dav/conflict.txt" $script:fullPassword
    $oldTag = $first.ETag
    Assert-Check "HEAD gives a strong entity tag" ($first.Status -eq 200 -and $oldTag -match '^"[0-9a-f]+-[0-9a-f]+"$') "tag: $oldTag"
    $propfind = Invoke-Dav "PROPFIND" "/dav/conflict.txt" $script:fullPassword @{ "Depth" = "0" }
    Assert-Check "PROPFIND getetag gives the same tag" ($propfind.Status -eq 207 -and $propfind.Text.Contains($oldTag.Trim('"'))) "answered $($propfind.Status)"

    Invoke-ClientShell "full" "printf '%s' '$v2' > /tmp/v2.txt" | Out-Null
    $dumped = Invoke-Rclone "full" @("copyto", "/tmp/v2.txt", ":webdav:conflict.txt", "-vv", "--dump", "headers")
    $lines = Select-DumpLines ($dumped.Output + "`n" + $dumped.Errors) "rclone-overwrite.dump.txt"
    Write-Log "  What rclone sent and received to overwrite the file:"
    foreach ($line in $lines) { Write-Log "    $line" }
    $sentIfMatch = @($lines | Where-Object { $_ -match '^If-Match:' }).Count -gt 0
    $script:rcloneSendsIfMatch = $sentIfMatch
    $current = Invoke-Dav "GET" "/dav/conflict.txt" $script:fullPassword
    $newTag = $current.ETag
    Assert-Check "rclone overwrites the file and the tag changes" ($dumped.Code -eq 0 -and $current.Text -eq $v2 -and $newTag -ne $oldTag) "old $oldTag, new $newTag"

    $stale = Invoke-Dav "PUT" "/dav/conflict.txt" $script:fullPassword @{ "If-Match" = $oldTag } "stale write"
    $after = Invoke-Dav "GET" "/dav/conflict.txt" $script:fullPassword
    $viaRclone = Invoke-Rclone "full" @("cat", ":webdav:conflict.txt")
    Assert-Check "a PUT with the old tag answers 412 and keeps the rclone content" ($stale.Status -eq 412 -and $after.Text -eq $v2 -and $viaRclone.Output -eq $v2 -and $after.ETag -eq $newTag) "PUT answered $($stale.Status)"
    $none = Invoke-Dav "PUT" "/dav/conflict.txt" $script:fullPassword @{ "If-None-Match" = "*" } "create only"
    Assert-Check "If-None-Match: * on an existing file answers 412" ($none.Status -eq 412) "answered $($none.Status)"
    $weak = Invoke-Dav "DELETE" "/dav/conflict.txt" $script:fullPassword @{ "If-Match" = $oldTag }
    $stillThere = Invoke-Dav "HEAD" "/dav/conflict.txt" $script:fullPassword
    Assert-Check "a DELETE with the old tag answers 412 and keeps the file" ($weak.Status -eq 412 -and $stillThere.Status -eq 200) "DELETE answered $($weak.Status)"

    $good = Invoke-Dav "PUT" "/dav/conflict.txt" $script:fullPassword @{ "If-Match" = $newTag } $v3
    $final = Invoke-Dav "GET" "/dav/conflict.txt" $script:fullPassword
    Assert-Check "a PUT with the current tag succeeds" ($good.Status -in 200, 201, 204 -and $final.Text -eq $v3 -and $final.ETag -ne $newTag) "PUT answered $($good.Status)"

    # rclone sends no precondition of its own, but --header-upload lets it carry the tag a program would have kept.
    $staleTag = $final.ETag
    Invoke-ClientShell "full" "printf '%s' 'a fourth version, which is a good deal longer than the third one' > /tmp/v4.txt" | Out-Null
    Invoke-ClientShell "full" "printf '%s' 'a fifth version from a second device, even longer than the fourth' > /tmp/v5.txt" | Out-Null
    $move = Invoke-Rclone "full" @("copyto", "/tmp/v4.txt", ":webdav:conflict.txt")
    $afterMove = Invoke-Dav "GET" "/dav/conflict.txt" $script:fullPassword
    # rclone skips a file whose size and modification time match the remote one, so the fourth version must differ in size.
    Assert-Check "a second rclone upload makes the tag of the third version stale" ($move.Code -eq 0 -and $afterMove.ETag -ne $staleTag -and $afterMove.Text -match 'fourth version') "tag $staleTag then $($afterMove.ETag)"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $refused = Invoke-Rclone "full" @("copyto", "/tmp/v5.txt", ":webdav:conflict.txt", "--header-upload", "If-Match: $staleTag", "-vv", "--dump", "headers")
    $seconds = [Math]::Round($timer.Elapsed.TotalSeconds, 1)
    $lines = Select-DumpLines ($refused.Output + "`n" + $refused.Errors) "rclone-stale-if-match.dump.txt"
    $puts = @($lines | Where-Object { $_ -match '^PUT /' }).Count
    $answers412 = @($lines | Where-Object { $_ -match '^HTTP/\S+ 412' }).Count
    Write-Log "  rclone with a stale If-Match: exit code $($refused.Code), $puts PUT sent, $answers412 answers 412, $seconds s."
    foreach ($line in ($lines | Where-Object { $_ -match '^PUT|^DELETE|^HTTP|^If-Match|^Attempt' } | ForEach-Object { if ($_.Length -gt 90) { $_.Substring(0, 90) } else { $_ } } | Select-Object -First 24)) { Write-Log "    $line" }
    $deletes = @($lines | Where-Object { $_ -match '^DELETE /' }).Count
    Assert-Check "rclone with a stale If-Match fails and the server refuses every attempt with 412" ($move.Code -eq 0 -and $refused.Code -ne 0 -and $puts -ge 1 -and $answers412 -eq $puts) "exit $($refused.Code), $puts PUT, $answers412 answers 412"
    $afterRefusal = Invoke-Dav "GET" "/dav/conflict.txt" $script:fullPassword
    Assert-Check "the stale content was never written" ($afterRefusal.Text -notmatch 'fifth version') "GET answered $($afterRefusal.Status)"
    # After a failed upload the webdav backend of rclone deletes the destination, with no precondition. The newer version
    # then goes to the trash like any deleted file, which is what the server promises.
    $script:rcloneOn412 = "exit code $($refused.Code), $puts PUT in $seconds s, then $deletes DELETE without If-Match"
    if ($deletes -gt 0) {
        $trash = Invoke-Api "GET" "/api/trash"
        $kept = $trash.Status -eq 200 -and @(($trash.Text | ConvertFrom-Json).items | Where-Object { $_.name -eq "conflict.txt" }).Count -ge 1
        Assert-Check "the version rclone deleted after the refusal is in the trash" $kept "GET /api/trash answered $($trash.Status)"
    }

    # The file may be gone (see above): put the fourth version back by hand, then let rclone carry the current tag.
    Assert-Api (Invoke-Dav "PUT" "/dav/conflict.txt" $script:fullPassword @{} "a sixth version put back by hand") @(200, 201, 204) "Putting the file back"
    $currentTag = (Invoke-Dav "HEAD" "/dav/conflict.txt" $script:fullPassword).ETag
    $accepted = Invoke-Rclone "full" @("copyto", "/tmp/v5.txt", ":webdav:conflict.txt", "--header-upload", "If-Match: $currentTag")
    $afterAccepted = Invoke-Dav "GET" "/dav/conflict.txt" $script:fullPassword
    Assert-Check "rclone with the current If-Match succeeds" ($accepted.Code -eq 0 -and $afterAccepted.Text -match 'fifth version' -and $afterAccepted.ETag -ne $currentTag) $accepted.Errors.Trim()
}

function Test-DetachedPassword {
    Write-Step "5. The folder is deleted"
    $before = Invoke-Rclone "limited" @("lsf", ":webdav:")
    Assert-Check "the limited password works before the deletion" ($before.Code -eq 0) $before.Errors.Trim()
    Assert-Api (Invoke-Api "DELETE" "/api/files?path=Phone") @(200, 204) "Deleting the folder"
    $after = Invoke-Rclone "limited" @("lsf", ":webdav:", "--retries", "1", "--low-level-retries", "1")
    $raw = Invoke-Dav "PROPFIND" "/dav/" $script:limitedPassword @{ "Depth" = "1" }
    Assert-Check "rclone gets an error from the limited password" ($after.Code -ne 0) "exit $($after.Code), $($after.Errors.Trim())"
    Assert-Check "the server answers 404 to it" ($raw.Status -eq 404) "answered $($raw.Status)"
    Assert-Api (Invoke-Api "POST" "/api/files/folders" @{ path = "Phone" }) @(200, 201) "Creating the folder again"
    $again = Invoke-Rclone "limited" @("lsf", ":webdav:", "--retries", "1", "--low-level-retries", "1")
    $rawAgain = Invoke-Dav "PROPFIND" "/dav/" $script:limitedPassword @{ "Depth" = "1" }
    Assert-Check "a folder of the same name does not bring the password back" ($again.Code -ne 0 -and $rawAgain.Status -eq 404) "exit $($again.Code), answered $($rawAgain.Status)"
    $list = Invoke-Api "GET" "/api/account/app-passwords"
    $detached = $false
    if ($list.Status -eq 200) { $detached = @(($list.Text | ConvertFrom-Json) | Where-Object { $_.folderDetached -eq $true }).Count -eq 1 }
    Assert-Check "the account lists the password as detached" $detached ""
    $fullStill = Invoke-Rclone "full" @("lsf", ":webdav:")
    Assert-Check "the full password still works" ($fullStill.Code -eq 0) $fullStill.Errors.Trim()
}

# ---------------------------------------------------------------------------------------------------------------------

New-Item -ItemType Directory -Force $OutputRoot | Out-Null
Set-Content -Path $logFile -Value "WebDAV client test of Tidhold, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
$failure = $null
try {
    Publish-Server
    Start-Environment
    Initialize-Account
    Test-BasicOperations
    Test-LargeFile
    Test-FolderLimit
    Test-EntityTags
    Test-DetachedPassword
    $state = (Invoke-Docker @("inspect", "-f", "{{.State.OOMKilled}} {{.State.Running}}", $serverName) "Inspecting the server").Trim()
    Assert-Check "the server stayed up within its memory limit" ($state -eq "false true") "state: $state"
}
catch {
    $failure = $_.Exception.Message
    Write-Log "ERROR: $failure" "Red"
    if ($_.ScriptStackTrace) { Write-Log $_.ScriptStackTrace }
    $logs = Invoke-Native @("logs", "--tail", "40", $serverName)
    if ($logs.Output) { Write-Log "--- server log (last lines) ---`n$($logs.Output)$($logs.Errors)" }
}
finally {
    Write-Step "Cleaning up"
    Remove-Environment
    $script:http.Dispose()
}

$failed = @($script:results | Where-Object { -not $_.passed })
$summary = [ordered]@{
    date = (Get-Date -Format "o"); cpus = $Cpus; memoryMegabytes = $MemoryMegabytes
    passed = @($script:results | Where-Object { $_.passed }).Count; failed = $failed.Count; error = $failure
    rcloneSendsIfMatch = $script:rcloneSendsIfMatch; rcloneOnStaleIfMatch = $script:rcloneOn412
    checks = $script:results
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -Path $resultsFile -Encoding UTF8
Write-Log "`n$($summary.passed) checks passed, $($summary.failed) failed. Results: $resultsFile"
if ($failure -or $failed.Count -gt 0) { exit 1 }
exit 0
