<#
.SYNOPSIS
Measures what one Tidhold server handles on a given machine size: runs the k6 scenarios of tests/load against the server in
a Docker container limited in processors, memory, disk throughput and network, and writes the figures to
<ARTIFACTS_ROOT>\Tidhold\load\<ProfileName>. Outside verify.ps1. See docs/operations/capacity.md.

.DESCRIPTION
1. Publishes the server for linux-x64 and builds the image of tests/load/server (skipped with -SkipBuild).
2. Seeds a template data volume once: an administrator, -Accounts people with documents, photos, a WebDAV app password and an
   open session, large files and public links (tests/load/seed.js). -Reseed starts it again.
3. Copies the template into a fresh volume, starts the server with the limits of the profile, checks that each limit
   applies (cgroup values, openssl, dd, curl), then runs the scenarios one after the other while a sampler records the
   processor time, memory and disk traffic of the container.
4. Writes per scenario the k6 summary, then results.json and summary.md for the profile.

The load generator plays the reverse proxy of a real installation: it sends X-Forwarded-Proto and X-Forwarded-For from
the Docker network, which the server trusts. TLS is the proxy's work and is not measured.
#>
[CmdletBinding()]
param (
    [string]$ProfileName = "reference",
    [double]$Cpus = 1,
    [int]$MemoryMegabytes = 512,
    [int]$SwapMegabytes = 0,
    # 0 means no limit.
    [int]$DiskMegabytesPerSecond = 30,
    # 0 means no limit.
    [int]$NetworkMegabitsPerSecond = 0,
    # Any of browse, signin, upload, download, sharing, webdav, chat and mixed, as a list or as one comma-separated string
    # (powershell -File passes a list that way).
    [AllowEmptyCollection()]
    [string[]]$Scenarios = @("browse", "signin", "upload", "download", "sharing", "webdav", "chat", "mixed"),
    # A run of the mixed scenario held this long at -SoakPeople people, after the other scenarios. 0 skips it.
    [int]$SoakMinutes = 0,
    [int]$SoakPeople = 20,
    # Short levels and steps, for a smoke run of the whole chain.
    [switch]$Quick,
    [int]$StepSeconds = 30,
    [int]$PauseSeconds = 5,
    [int]$TransferStepSeconds = 45,
    [int]$ChatStepSeconds = 45,
    [int]$MixedStepSeconds = 45,
    [string]$BrowseLevels = "10,25,50,100,200,300",
    [string]$SignInLevels = "5,10,20,40,80",
    [string]$UploadLevels = "1,2,4,8",
    [string]$DownloadLevels = "1,2,4,8,16",
    [string]$SharingLevels = "1,2,4,8,16",
    [string]$WebDavLevels = "25,50,100,200,400",
    [string]$ChatLevels = "25,50,100,200,400",
    [string]$MixedLevels = "5,10,20,40,80",
    [int]$ThinkSeconds = 5,
    [int]$PollSeconds = 5,
    [int]$MixedPollSeconds = 30,
    [int]$UploadMegabytes = 64,
    [int]$ChatSendSeconds = 20,
    [int]$ChatGroupSize = 5,
    [int]$P95TargetMilliseconds = 500,
    [int]$ChatTargetMilliseconds = 1000,
    [double]$ErrorTarget = 0.01,
    [int]$Accounts = 100,
    [int]$DocumentsPerAccount = 30,
    [int]$LargeFileAccounts = 10,
    [int]$LargeFileMegabytes = 100,
    # The request limit of the server counts per account and per address. The scenarios measure the server, not that
    # limit, so it is raised for them.
    [int]$RequestLimit = 1000000,
    [switch]$SkipBuild,
    [switch]$Reseed,
    # Removes the template volume, the network and the server image at the end, once the campaign is over.
    [switch]$RemoveAll,
    # Reads again the results a run left in its folder, without running anything: after a run whose reading failed.
    [switch]$ReadOnly,
    [string]$OutputRoot = "",
    # Prefix of the containers and of the run volume. Two runs with different prefixes, addresses, port and processors can
    # share the machine, for example an endurance run beside shorter ones.
    [string]$Instance = "tidhold-load",
    [string]$NetworkName = "tidhold-load",
    [string]$Subnet = "172.31.250.0/24",
    [string]$ServerAddress = "172.31.250.10",
    [string]$ClientAddress = "172.31.250.20",
    [int]$HostPort = 18080,
    [string]$K6Image = "grafana/k6:2.4.0",
    [string]$ServerImage = "tidhold-load-server",
    # Logical processors of the load generator. The server gets one logical processor per physical core from 0 (0,2,4...)
    # unless -ServerCpuSet says otherwise, so that the two never share a core.
    [string]$LoadCpuSet = "8-15",
    [string]$ServerCpuSet = "",
    [string]$SeedCpuSet = "0-7",
    [int]$SeedMemoryMegabytes = 4096,
    [int]$SampleSeconds = 2,
    [int]$StartTimeoutSeconds = 120,
    [int]$CheckSeconds = 5
)

$ErrorActionPreference = 'Stop'
$knownScenarios = @("browse", "signin", "upload", "download", "sharing", "webdav", "chat", "mixed")
$Scenarios = @($Scenarios | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($name in $Scenarios) {
    if ($knownScenarios -notcontains $name) { throw "Unknown scenario '$name'. Known scenarios: $($knownScenarios -join ', ')." }
}
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# Same rule as verify.ps1 and Directory.Build.props (charter 1.1).
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT } else { "D:\Claude\Temp" }
if (-not $OutputRoot) { $OutputRoot = Join-Path $artifactsRoot "Tidhold\load" }
$publishDirectory = Join-Path $OutputRoot "publish"
$seedDirectory = Join-Path $OutputRoot "seed"
$fixtures = Join-Path $seedDirectory "fixtures"
$out = Join-Path $OutputRoot $ProfileName
$loadScripts = Join-Path $root "tests\load"
$serverName = "$Instance-server"
$clientName = "$Instance-client"
$templateVolume = "tidhold-load-template"
$runVolume = "$Instance-run"
$dockerLog = Join-Path $out "docker.log"
$photoNames = 1..6 | ForEach-Object { "photo-$_.jpg" }

if ($Quick) {
    $StepSeconds = 15; $PauseSeconds = 5; $TransferStepSeconds = 20; $ChatStepSeconds = 20; $MixedStepSeconds = 20
    $BrowseLevels = "10,50"; $SignInLevels = "5,20"; $UploadLevels = "1,4"; $DownloadLevels = "1,4"; $SharingLevels = "1,4"
    $WebDavLevels = "25,100"; $ChatLevels = "25,100"; $MixedLevels = "5,20"
}

function Write-Step ($message) {
    Write-Host "`n=== $message ===" -ForegroundColor Cyan
}

function Get-EpochMilliseconds {
    return [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
}

# Runs a native command with its output in a log file. Windows PowerShell turns every line a native command writes on
# standard error into an error record, which would stop the script under ErrorActionPreference Stop.
function Invoke-Logged ([string]$LogFile, [string[]]$Arguments, [string]$Command = "docker") {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $Command @Arguments 2>&1 | ForEach-Object { "$_" } | Out-File -FilePath $LogFile -Append -Encoding utf8
    }
    finally {
        $ErrorActionPreference = $previous
    }
    return $LASTEXITCODE
}

function Invoke-Checked ([string[]]$Arguments, [string]$What) {
    $code = Invoke-Logged $dockerLog $Arguments
    if ($code -ne 0) { throw "$What failed (exit code $code). See $dockerLog." }
}

function Remove-Container ([string]$Name) {
    Invoke-Logged $dockerLog @("rm", "-f", $Name) | Out-Null
}

function Write-LinuxFile ([string]$Path, [string]$Text) {
    [IO.File]::WriteAllText($Path, ($Text -replace "`r`n", "`n"))
}

function Get-ServerCpuSet ([double]$Count) {
    if ($ServerCpuSet) { return $ServerCpuSet }
    $whole = [int][Math]::Ceiling($Count)
    return ((0..($whole - 1)) | ForEach-Object { $_ * 2 }) -join ","
}

function Build-Server {
    Write-Step "Publishing the server for linux-x64 and building $ServerImage"
    if (-not (Test-Path "web/node_modules")) {
        npm --prefix web ci --no-fund --no-audit
        if ($LASTEXITCODE -ne 0) { throw "npm ci failed." }
    }
    npm --prefix web run build
    if ($LASTEXITCODE -ne 0) { throw "The interface build failed." }
    $server = Join-Path $publishDirectory "server"
    if (Test-Path $server) { Remove-Item -Recurse -Force $server }
    dotnet publish src/Tidhold.Server/Tidhold.Server.csproj -c Release -r linux-x64 --self-contained -o $server -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Publishing the server failed." }
    $version = (dotnet msbuild src/Tidhold.Server/Tidhold.Server.csproj -t:MinVer -getProperty:MinVerVersion -nologo).Trim()
    $commit = (git rev-parse --short HEAD).Trim()
    Write-LinuxFile (Join-Path $publishDirectory "version.txt") "$version ($commit)"
    Invoke-Checked @("build", "-q", "-t", $ServerImage, "-f", (Join-Path $loadScripts "server\Dockerfile"), $publishDirectory) "Building the server image"
}

function Wait-ServerReady {
    $deadline = (Get-Date).AddSeconds($StartTimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $running = (& docker inspect -f "{{.State.Running}}" $serverName).Trim()
        if ($running -ne "true") { throw "The server container stopped while starting. Its output: docker logs $serverName" }
        $code = Invoke-Logged $dockerLog @("exec", $serverName, "curl", "-fsS", "-o", "/dev/null", "http://127.0.0.1:5000/health/ready")
        if ($code -eq 0) { return }
        Start-Sleep -Seconds 1
    }
    throw "The server did not answer /health/ready within $StartTimeoutSeconds seconds."
}

function Get-DataDevice ([string]$Volume) {
    $line = (& docker run --rm --entrypoint sh -v "${Volume}:/data" $ServerImage -c "grep ' /data ' /proc/self/mountinfo").Trim()
    $device = ($line -split ' - ')[1].Split(' ')[1]
    if (-not $device.StartsWith("/dev/")) { throw "The data volume is not on a block device ($line): the disk limit cannot be set." }
    return $device
}

function Start-Server ([string]$Volume, [double]$ProcessorCount, [string]$CpuSet, [int]$Memory, [int]$Swap, [int]$Disk, [bool]$ShapeNetwork) {
    Remove-Container $serverName
    $arguments = @(
        "run", "-d", "--name", $serverName, "--network", $NetworkName, "--ip", $ServerAddress,
        "-p", "127.0.0.1:${HostPort}:5000",
        "--cpus", "$ProcessorCount", "--cpuset-cpus", $CpuSet,
        "--memory", "${Memory}m", "--memory-swap", "$($Memory + $Swap)m",
        "-v", "${Volume}:/var/lib/tidhold",
        "-e", "Tidhold__RateLimiting__PermitLimit=$RequestLimit",
        "-e", "Tidhold__ReverseProxy__KnownNetworks__0=$Subnet"
    )
    if ($Disk -gt 0) {
        $device = Get-DataDevice $Volume
        $arguments += @("--device-read-bps", "${device}:${Disk}mb", "--device-write-bps", "${device}:${Disk}mb")
    }
    if ($ShapeNetwork) { $arguments += @("--cap-add", "NET_ADMIN") }
    Invoke-Checked ($arguments + @($ServerImage)) "Starting the server"
    Wait-ServerReady
}

function Start-Client ([bool]$ShapeNetwork) {
    Remove-Container $clientName
    $arguments = @("run", "-d", "--name", $clientName, "--network", $NetworkName, "--ip", $ClientAddress, "--cpuset-cpus", $LoadCpuSet, "--user", "root", "--entrypoint", "sleep")
    if ($ShapeNetwork) { $arguments += @("--cap-add", "NET_ADMIN") }
    Invoke-Checked ($arguments + @($ServerImage, "infinity")) "Starting the load generator's network"
}

function Invoke-K6 ([string]$Script, [hashtable]$Environment, [string]$LogName, [string]$Network = "container:$clientName", [string]$Url = "http://${ServerAddress}:5000", [string]$OutDirectory = "/out") {
    $arguments = @("run", "--rm", "--network", $Network, "--cpuset-cpus", $LoadCpuSet,
        "-e", "K6_AUTO_EXTENSION_RESOLUTION=false", "-e", "TIDHOLD_URL=$Url", "-e", "SEED_DIR=/seed", "-e", "OUT_DIR=$OutDirectory",
        "-e", "P95_TARGET_MS=$P95TargetMilliseconds", "-e", "ERROR_TARGET=$ErrorTarget", "-e", "PHOTOS=$($photoNames -join ',')",
        "-v", "${loadScripts}:/scripts:ro", "-v", "${seedDirectory}:/seed", "-v", "${fixtures}:/fixtures:ro", "-v", "${out}:/out")
    foreach ($name in $Environment.Keys) { $arguments += @("-e", "$name=$($Environment[$name])") }
    $arguments += @($K6Image, "run", "-q", "/scripts/$Script")
    $log = Join-Path $out "$LogName.k6.log"
    $code = Invoke-Logged $log $arguments
    Get-Content $log -Tail 12 | Write-Host
    # 99: some thresholds were crossed. That is expected beyond capacity and is what the levels are there to find.
    if ($code -ne 0 -and $code -ne 99) { Write-Warning "k6 ended with exit code $code for $Script. See $log." }
}

function New-Fixtures {
    if ((@($photoNames | Where-Object { -not (Test-Path (Join-Path $fixtures $_)) })).Count -eq 0) { return }
    New-Item -ItemType Directory -Force $fixtures | Out-Null
    $script = Join-Path $fixtures "make-photos.sh"
    # Six 12-megapixel colour JPEG files of about 3 MB, like phone photos: noise softened so that it compresses like a
    # picture, made with the vips tool of the server image.
    Write-LinuxFile $script (@(
        'set -e', 'cd /tmp',
        'for i in 1 2 3 4 5 6; do',
        '  for c in r g b; do vips gaussnoise $c.v 4000 3000 --sigma 40 --mean 128; done',
        '  vips bandjoin "r.v g.v b.v" c.v && vips copy c.v s.v --interpretation srgb && vips gaussblur s.v d.v 1.1',
        '  vips copy d.v /f/photo-$i.jpg[Q=85]',
        'done') -join "`n")
    Invoke-Checked @("run", "--rm", "--user", "root", "--entrypoint", "sh", "-v", "${fixtures}:/f", $ServerImage, "/f/make-photos.sh") "Making the photos"
}

function Initialize-Template {
    $accountsFile = Join-Path $seedDirectory "accounts.json"
    $current = if (Test-Path $accountsFile) { Get-Content $accountsFile -Raw | ConvertFrom-Json } else { $null }
    $volumeExists = (& docker volume ls -q --filter "name=^${templateVolume}$") -eq $templateVolume
    $templateFits = $current -and $volumeExists -and $current.accounts.Count -eq $Accounts -and $current.largeFileAccounts -eq $LargeFileAccounts -and
        $current.largeFileMegabytes -eq $LargeFileMegabytes -and $current.documentsPerAccount -eq $DocumentsPerAccount
    if ($templateFits -and -not $Reseed) { return }

    Write-Step "Seeding the template volume ($Accounts accounts)"
    New-Fixtures
    Remove-Container $serverName
    Invoke-Logged $dockerLog @("volume", "rm", "-f", $templateVolume) | Out-Null
    if (Test-Path $accountsFile) { Remove-Item $accountsFile }
    Invoke-Checked @("volume", "create", $templateVolume) "Creating the template volume"
    Start-Client $false
    Start-Server $templateVolume 4 $SeedCpuSet $SeedMemoryMegabytes 0 0 $false
    $setupCode = (& docker exec $serverName cat /var/lib/tidhold/setup-code).Trim()
    $environment = @{ SETUP_CODE = $setupCode; ACCOUNTS = $Accounts; DOCUMENTS_PER_ACCOUNT = $DocumentsPerAccount; LARGE_FILE_ACCOUNTS = $LargeFileAccounts; LARGE_FILE_MB = $LargeFileMegabytes }
    New-Item -ItemType Directory -Force $out | Out-Null
    Invoke-K6 "seed.js" $environment "seed"
    if (-not (Test-Path $accountsFile)) { throw "The seeding wrote no accounts file. See $(Join-Path $out 'seed.k6.log')." }
    # A clean stop checkpoints the SQLite journal into the database file, so the copies start from a closed database.
    Invoke-Checked @("stop", "-t", "60", $serverName) "Stopping the seeded server"
    Remove-Container $serverName
}

function Copy-Template {
    Invoke-Logged $dockerLog @("volume", "rm", "-f", $runVolume) | Out-Null
    Invoke-Checked @("volume", "create", $runVolume) "Creating the run volume"
    Invoke-Checked @("run", "--rm", "--user", "root", "--entrypoint", "sh", "-v", "${templateVolume}:/from:ro", "-v", "${runVolume}:/to", $ServerImage, "-c", "cp -a /from/. /to/") "Copying the template"
    # The copy leaves the files in the page cache of the Docker machine, outside the memory and disk limits of the server
    # container: the server would read them at memory speed. Emptying that cache makes the first reads come from the disk,
    # as they would after a restart. It touches nothing but the cache of the Docker machine.
    Invoke-Checked @("run", "--rm", "--privileged", "--user", "root", "--entrypoint", "sh", $ServerImage, "-c", "sync && echo 3 > /proc/sys/vm/drop_caches") "Emptying the page cache of the Docker machine"
}

function Set-NetworkLimit {
    if ($NetworkMegabitsPerSecond -le 0) { return }
    # A token bucket on the way out of each side: the server's for downloads, the load generator's for uploads.
    $burst = [Math]::Max(32, [int]($NetworkMegabitsPerSecond * 1000 / 8 / 100))
    foreach ($container in @($serverName, $clientName)) {
        Invoke-Checked @("exec", "--user", "root", $container, "tc", "qdisc", "add", "dev", "eth0", "root", "tbf", "rate", "${NetworkMegabitsPerSecond}mbit", "burst", "${burst}kb", "latency", "50ms") "Shaping the network of $container"
    }
}

function Get-Number ([string]$Text, [string]$Pattern) {
    $match = [regex]::Match($Text, $Pattern)
    if (-not $match.Success) { return $null }
    return [double]::Parse($match.Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture)
}

function Test-Limits ($Seed) {
    Write-Step "Checking that each limit applies"
    $checks = [ordered]@{}
    $cgroup = (& docker exec $serverName sh -c "echo cpu.max=`$(cat /sys/fs/cgroup/cpu.max) cpuset=`$(cat /sys/fs/cgroup/cpuset.cpus.effective) memory.max=`$(cat /sys/fs/cgroup/memory.max) swap.max=`$(cat /sys/fs/cgroup/memory.swap.max) io.max=`$(cat /sys/fs/cgroup/io.max)") -join " "
    $checks.cgroup = $cgroup.Trim()
    # SHA-512 uses plain integer instructions on every common processor, unlike SHA-256, which some processors accelerate.
    # The same command is given to readers in docs/operations/capacity.md. Four processes at once show the processor limit.
    $single = (& docker exec $serverName sh -c "openssl speed -seconds 3 -bytes 16384 sha512 2>/dev/null | tail -1") -join "`n"
    $multi = (& docker exec $serverName sh -c "openssl speed -multi 4 -seconds 3 -bytes 16384 sha512 2>/dev/null | tail -1") -join "`n"
    $checks.sha512SingleMBps = [Math]::Round((Get-Number $single 'sha512\s+([\d.]+)k') / 1000, 0)
    $checks.sha512FourProcessesMBps = [Math]::Round((Get-Number $multi 'sha512\s+([\d.]+)k') / 1000, 0)
    $megabytes = if ($DiskMegabytesPerSecond -gt 0) { [Math]::Max(64, $DiskMegabytesPerSecond * $CheckSeconds) } else { 512 }
    $megabytes = [Math]::Min($megabytes, [int]($MemoryMegabytes / 2))
    $write = (& docker exec --user root $serverName sh -c "dd if=/dev/zero of=/var/lib/tidhold/.ddcheck bs=1M count=$megabytes oflag=direct 2>&1 | tail -1") -join ""
    $read = (& docker exec --user root $serverName sh -c "dd if=/var/lib/tidhold/.ddcheck of=/dev/null bs=1M iflag=direct 2>&1 | tail -1; rm -f /var/lib/tidhold/.ddcheck") -join ""
    $checks.diskWriteMBps = Get-Number $write '([\d.]+) MB/s'
    $checks.diskReadMBps = Get-Number $read '([\d.]+) MB/s'
    if ($null -eq $checks.diskReadMBps) { $checks.diskReadMBps = (Get-Number $read '([\d.]+) GB/s') * 1000 }
    if ($null -eq $checks.diskWriteMBps) { $checks.diskWriteMBps = (Get-Number $write '([\d.]+) GB/s') * 1000 }
    if ($Seed.links.file) {
        $url = "http://${ServerAddress}:5000/s/$($Seed.links.file)/download"
        $speeds = 1..2 | ForEach-Object {
            (& docker exec $clientName curl -s -o /dev/null --max-time $CheckSeconds -w "%{speed_download}" -H "X-Forwarded-Proto: https" -H "X-Forwarded-For: 10.80.0.1" $url) -join ""
        }
        # The second read comes from the page cache when memory allows, so that it measures the network rather than the disk.
        $checks.networkDownloadMbps = [Math]::Round([double]$speeds[1] * 8 / 1000000, 1)
        $account = $Seed.accounts[0]
        $cookie = ($account.cookies.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join "; "
        $uploadUrl = "http://${ServerAddress}:5000/api/files/content?path=network-check.bin&overwrite=true"
        & docker exec $clientName sh -c "head -c 200M /dev/zero > /tmp/network-check.bin" | Out-Null
        $upload = (& docker exec $clientName curl -s -o /dev/null --max-time $CheckSeconds -w "%{speed_upload}" -T /tmp/network-check.bin -H "X-Forwarded-Proto: https" -H "X-Forwarded-For: 10.80.0.2" -H "Cookie: $cookie" -H "X-XSRF-TOKEN: $($account.xsrf)" -H "Content-Type: application/octet-stream" $uploadUrl) -join ""
        $checks.networkUploadMbps = [Math]::Round([double]$upload * 8 / 1000000, 1)
    }
    $checks.Keys | ForEach-Object { Write-Host ("  {0}: {1}" -f $_, $checks[$_]) }
    return $checks
}

function Start-Sampler {
    $script = Join-Path $out "sampler.sh"
    Write-LinuxFile $script (@(
        'pid=$(cut -d" " -f1 /proc/1/task/1/children)',
        'echo "time_ms,cpu_usec,memory_bytes,anon_bytes,file_bytes,rss_kb,hwm_kb,io_read_bytes,io_write_bytes,oom_kills,processes" >> /tmp/samples.csv',
        'while :; do',
        '  t=$(date +%s%3N)',
        '  cpu=$(awk "/^usage_usec/{print \$2}" /sys/fs/cgroup/cpu.stat)',
        '  mem=$(cat /sys/fs/cgroup/memory.current)',
        '  anon=$(awk "/^anon /{print \$2}" /sys/fs/cgroup/memory.stat)',
        '  file=$(awk "/^file /{print \$2}" /sys/fs/cgroup/memory.stat)',
        '  rss=$(awk "/^VmRSS/{print \$2}" /proc/$pid/status 2>/dev/null)',
        '  hwm=$(awk "/^VmHWM/{print \$2}" /proc/$pid/status 2>/dev/null)',
        '  io=$(awk "{for(i=2;i<=NF;i++){split(\$i,a,\"=\");if(a[1]==\"rbytes\")r+=a[2];if(a[1]==\"wbytes\")w+=a[2]}}END{print r+0\",\"w+0}" /sys/fs/cgroup/io.stat)',
        '  oom=$(awk "/^oom_kill /{print \$2}" /sys/fs/cgroup/memory.events)',
        '  procs=$(wc -l < /sys/fs/cgroup/cgroup.procs)',
        "  echo `"`$t,`$cpu,`$mem,`$anon,`$file,`${rss:-0},`${hwm:-0},`$io,`$oom,`$procs`" >> /tmp/samples.csv",
        "  sleep $SampleSeconds",
        'done') -join "`n")
    Invoke-Checked @("cp", $script, "${serverName}:/tmp/sampler.sh") "Copying the sampler"
    Invoke-Checked @("exec", "-d", "--user", "root", $serverName, "sh", "/tmp/sampler.sh") "Starting the sampler"
}

# The server must still be up after each scenario. A crash or an out-of-memory kill is recorded, and the server started
# again so that the next scenario still measures something.
function Test-ServerAlive ([string]$After) {
    $state = (& docker inspect -f "{{.State.Running}} {{.State.OOMKilled}} {{.State.ExitCode}}" $serverName).Trim()
    if ($state.StartsWith("true")) { return }
    $script:crashes += [ordered]@{ after = $After; state = $state; time = Get-EpochMilliseconds }
    Write-Warning "The server stopped during $After ($state). Starting it again."
    Invoke-Logged (Join-Path $out "server-crash-$After.log") @("logs", $serverName) | Out-Null
    Invoke-Checked @("start", $serverName) "Restarting the server"
    Wait-ServerReady
    Start-Sampler
    Set-NetworkLimitServerOnly
}

function Set-NetworkLimitServerOnly {
    if ($NetworkMegabitsPerSecond -le 0) { return }
    $burst = [Math]::Max(32, [int]($NetworkMegabitsPerSecond * 1000 / 8 / 100))
    Invoke-Logged $dockerLog @("exec", "--user", "root", $serverName, "tc", "qdisc", "replace", "dev", "eth0", "root", "tbf", "rate", "${NetworkMegabitsPerSecond}mbit", "burst", "${burst}kb", "latency", "50ms") | Out-Null
}

function Invoke-Chat ([string]$Levels, [int]$Step, [string]$LogName) {
    $saved = @{}
    $variables = @{
        TIDHOLD_URL = "http://127.0.0.1:$HostPort"; SEED_DIR = $seedDirectory; OUT_DIR = $out; LEVELS = $Levels; STEP_SECONDS = $Step
        PAUSE_SECONDS = $PauseSeconds; CHAT_SEND_SECONDS = $ChatSendSeconds; GROUP_SIZE = $ChatGroupSize; SUMMARY_NAME = $LogName
    }
    foreach ($name in $variables.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, [string]$variables[$name])
    }
    try {
        $code = Invoke-Logged (Join-Path $out "$LogName.node.log") @((Join-Path $loadScripts "chat.mjs")) "node"
        Get-Content (Join-Path $out "$LogName.node.log") -Tail 8 | Write-Host
        if ($code -ne 0) { Write-Warning "The chat scenario ended with exit code $code." }
    }
    finally {
        foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# Reading the results

function Read-Samples {
    $file = Join-Path $out "samples.csv"
    if (-not (Test-Path $file)) { return @() }
    return @(Import-Csv $file | Where-Object { $_.time_ms -ne "time_ms" -and $_.cpu_usec } | ForEach-Object {
            [pscustomobject]@{
                Time = [double]$_.time_ms; Cpu = [double]$_.cpu_usec; Memory = [double]$_.memory_bytes; Anon = [double]$_.anon_bytes
                Rss = [double]$_.rss_kb; Read = [double]$_.io_read_bytes; Write = [double]$_.io_write_bytes; Oom = [double]$_.oom_kills
            }
        })
}

function Get-WindowUsage ($Samples, [double]$From, [double]$To) {
    $window = @($Samples | Where-Object { $_.Time -ge $From -and $_.Time -le $To })
    if ($window.Count -lt 2) { return $null }
    $first = $window[0]; $last = $window[-1]
    $milliseconds = $last.Time - $first.Time
    # A restart of the server resets the counters: a negative difference means the window holds a restart.
    $cpu = if ($last.Cpu -ge $first.Cpu) { ($last.Cpu - $first.Cpu) / $milliseconds / 10 } else { $null }
    return [ordered]@{
        cpuPercent = if ($null -ne $cpu) { [Math]::Round($cpu, 0) } else { $null }
        memoryPeakMB = [Math]::Round((($window | Measure-Object Memory -Maximum).Maximum) / 1MB, 0)
        anonPeakMB = [Math]::Round((($window | Measure-Object Anon -Maximum).Maximum) / 1MB, 0)
        rssPeakMB = [Math]::Round((($window | Measure-Object Rss -Maximum).Maximum) / 1024, 0)
        diskReadMBps = [Math]::Round([Math]::Max([double]0, [double]($last.Read - $first.Read)) / $milliseconds / 1000, 1)
        diskWriteMBps = [Math]::Round([Math]::Max([double]0, [double]($last.Write - $first.Write)) / $milliseconds / 1000, 1)
    }
}

function Get-Values ($Summary, [string]$Name) {
    $property = $Summary.metrics.PSObject.Properties[$Name]
    if ($property) { return $property.Value.values }
    return $null
}

function Get-Round ($Value, [int]$Digits = 0) {
    if ($null -eq $Value) { return $null }
    return [Math]::Round([double]$Value, $Digits)
}

function Read-SteppedScenario ([string]$Name, [string]$Levels, [int]$Step, $Samples, [string]$Kind = "") {
    $file = Join-Path $out "$Name-summary.json"
    if (-not (Test-Path $file)) { return $null }
    $summary = Get-Content $file -Raw | ConvertFrom-Json
    $start = [double]$summary.setup_data.start
    $rows = @()
    $index = 0
    foreach ($level in ($Levels -split ',' | ForEach-Object { [int]$_ })) {
        $tag = if ($Kind) { "level:$level,kind:$Kind" } else { "level:$level" }
        $duration = Get-Values $summary "http_req_duration{$tag}"
        $failed = Get-Values $summary "http_req_failed{level:$level}"
        $requests = Get-Values $summary "http_reqs{level:$level}"
        $received = Get-Values $summary "data_received{level:$level}"
        $sent = Get-Values $summary "data_sent{level:$level}"
        $from = $start + $index * ($Step + $PauseSeconds) * 1000
        $row = [ordered]@{
            level = $level
            p95Ms = Get-Round $duration.'p(95)'
            p99Ms = Get-Round $duration.'p(99)'
            medianMs = Get-Round $duration.med
            errorRate = Get-Round $failed.rate 4
            requestsPerSecond = if ($requests) { Get-Round ($requests.count / $Step) 1 } else { $null }
            receivedMBps = if ($received) { Get-Round ($received.count / $Step / 1000000) 1 } else { $null }
            sentMBps = if ($sent) { Get-Round ($sent.count / $Step / 1000000) 1 } else { $null }
        }
        foreach ($extra in @("transfer_bytes", "transfer_file_ms", "signin_accepted", "signin_busy", "signin_failed", "signin_ms", "signin_rejected_ms", "signin_browse_ms", "archives_completed", "new_thumbnail_ms")) {
            $values = Get-Values $summary "$extra{level:$level}"
            if (-not $values) { continue }
            switch -Wildcard ($extra) {
                "*_ms" { $row["${extra}_p95"] = Get-Round $values.'p(95)' }
                "*_busy" { $row[$extra] = Get-Round $values.rate 4 }
                "transfer_bytes" { $row.transferMBps = Get-Round ($values.count / $Step / 1000000) 1 }
                default { $row["${extra}_per_second"] = Get-Round ($values.count / $Step) 2 }
            }
        }
        if ($Name -eq "sharing") {
            $row.linkPageP95Ms = Get-Round (Get-Values $summary "http_req_duration{level:$level,name:link-page}").'p(95)'
            $row.archiveP95Ms = Get-Round (Get-Values $summary "http_req_duration{level:$level,name:archive}").'p(95)'
        }
        if ($Name -eq "mixed" -or $Name -eq "soak") {
            foreach ($kindName in @("browse", "chat", "dav", "upload", "download")) {
                $row["${kindName}P95Ms"] = Get-Round (Get-Values $summary "http_req_duration{level:$level,kind:$kindName}").'p(95)'
            }
        }
        $usage = Get-WindowUsage $Samples $from ($from + $Step * 1000)
        if ($usage) { foreach ($key in $usage.Keys) { $row[$key] = $usage[$key] } }
        $rows += $row
        $index++
    }
    return $rows
}

function Read-Chat ([string]$Name, $Samples) {
    $file = Join-Path $out "$Name-summary.json"
    if (-not (Test-Path $file)) { return $null }
    $summary = Get-Content $file -Raw | ConvertFrom-Json
    return @($summary.levels | ForEach-Object {
            $row = [ordered]@{
                level = $_.level; connected = $_.connected; openFailures = $_.openFailures; broken = $_.broken; reconnections = $_.reconnections
                messages = $_.messages; sendErrors = $_.sendErrors; delivered = $_.delivered; expected = $_.expected
                deliveryP50Ms = $_.deliveryP50; deliveryP95Ms = $_.deliveryP95; deliveryP99Ms = $_.deliveryP99; sendP95Ms = $_.sendP95
            }
            $usage = Get-WindowUsage $Samples ([double]$_.start) ([double]$_.end)
            if ($usage) { foreach ($key in $usage.Keys) { $row[$key] = $usage[$key] } }
            $row
        })
}

# The highest level that kept every request under the targets, or 0 when even the first level missed them.
function Get-BestLevel ($Rows, [string]$LatencyField = "p95Ms", [double]$Target = $P95TargetMilliseconds) {
    $best = 0
    foreach ($row in $Rows) {
        if ($null -eq $row[$LatencyField] -or $row[$LatencyField] -ge $Target) { break }
        if ($row.Contains("errorRate") -and $row.errorRate -ge $ErrorTarget) { break }
        if ($row.Contains("expected") -and $row.expected -gt 0 -and $row.delivered / $row.expected -lt (1 - $ErrorTarget)) { break }
        if ($row.Contains("openFailures") -and $row.openFailures -gt 0) { break }
        $best = $row.level
    }
    return $best
}

function Read-ServerLog {
    $log = Join-Path $out "server.log"
    if ($ReadOnly) {
        if (-not (Test-Path $log)) { return $null }
    }
    else {
        if (Test-Path $log) { Remove-Item $log }
        Invoke-Logged $log @("logs", $serverName) | Out-Null
    }
    $text = Get-Content $log -Raw
    $count = { param($pattern) ([regex]::Matches($text, $pattern)).Count }
    return [ordered]@{
        sqliteBusyOrLocked = & $count '(?i)database is locked|SQLITE_BUSY|SQLITE_LOCKED|database table is locked'
        unhandledErrors = & $count '(?m)^fail: '
        hashBusy = & $count 'Every password hash computation stayed taken'
        warnings = & $count '(?m)^warn: '
        outOfMemory = & $count 'OutOfMemoryException'
    }
}

function Write-Summary ($Results) {
    $lines = @("# Load test: $ProfileName", "", "Tidhold $($Results.version), $($Results.date). Limits: $($Results.limits | ConvertTo-Json -Compress).", "",
        "Checks: $($Results.checks | ConvertTo-Json -Compress)", "", "Server log: $($Results.serverLog | ConvertTo-Json -Compress)", "")
    if ($Results.crashes.Count -gt 0) { $lines += @("Crashes: $($Results.crashes | ConvertTo-Json -Compress)", "") }
    foreach ($property in $Results.scenarios.Keys) {
        $scenario = $Results.scenarios[$property]
        $lines += @("## $property", "", "Best level within the targets: $($scenario.bestLevel)", "")
        $rows = @($scenario.levels)
        if ($rows.Count -eq 0) { continue }
        $columns = @($rows[0].Keys)
        $lines += "| " + ($columns -join " | ") + " |"
        $lines += "|" + (($columns | ForEach-Object { "---" }) -join "|") + "|"
        foreach ($row in $rows) { $lines += "| " + (($columns | ForEach-Object { "$($row[$_])" }) -join " | ") + " |" }
        $lines += ""
    }
    Write-LinuxFile (Join-Path $out "summary.md") ($lines -join "`n")
}

# ---------------------------------------------------------------------------------------------------------------------

$script:crashes = @()
$runStart = Get-Date
docker version --format "{{.Server.Version}}" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Docker is not running. Start Docker Desktop (or the Docker service), then try again." }
New-Item -ItemType Directory -Force $OutputRoot | Out-Null
if ($ReadOnly -and -not (Test-Path $out)) { throw "No results to read in $out." }
if (-not $ReadOnly) {
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    New-Item -ItemType Directory -Force $out | Out-Null
}
$checksFile = Join-Path $out "checks.json"

$common = @{ THINK_SECONDS = $ThinkSeconds; PAUSE_SECONDS = $PauseSeconds }
$plan = [ordered]@{
    browse = @{ Script = "browse.js"; Levels = $BrowseLevels; Step = $StepSeconds; Environment = @{} }
    signin = @{ Script = "signin.js"; Levels = $SignInLevels; Step = $StepSeconds; Environment = @{} }
    upload = @{ Script = "transfer.js"; Levels = $UploadLevels; Step = $TransferStepSeconds; Environment = @{ MODE = "upload"; UPLOAD_MB = $UploadMegabytes } }
    download = @{ Script = "transfer.js"; Levels = $DownloadLevels; Step = $TransferStepSeconds; Environment = @{ MODE = "download" } }
    sharing = @{ Script = "sharing.js"; Levels = $SharingLevels; Step = $StepSeconds; Environment = @{} }
    webdav = @{ Script = "webdav.js"; Levels = $WebDavLevels; Step = $StepSeconds; Environment = @{ POLL_SECONDS = $PollSeconds } }
    mixed = @{ Script = "mixed.js"; Levels = $MixedLevels; Step = $MixedStepSeconds; Environment = @{ MIXED_POLL_SECONDS = $MixedPollSeconds; CHAT_SEND_SECONDS = 30 } }
}

try {
    if ($ReadOnly) {
        $checks = if (Test-Path $checksFile) { Get-Content $checksFile -Raw | ConvertFrom-Json } else { $null }
    }
    else {
        if (-not $SkipBuild) { Build-Server }
        $networkExists = (& docker network ls -q --filter "name=^${NetworkName}$") -ne $null
        if (-not $networkExists) { Invoke-Checked @("network", "create", "--subnet", $Subnet, $NetworkName) "Creating the network" }
        Initialize-Template
        $seed = Get-Content (Join-Path $seedDirectory "accounts.json") -Raw | ConvertFrom-Json

        Write-Step "Starting the server: $Cpus processor(s), $MemoryMegabytes MB, disk $DiskMegabytesPerSecond MB/s, network $NetworkMegabitsPerSecond Mbit/s (0: no limit)"
        Copy-Template
        $shape = $NetworkMegabitsPerSecond -gt 0
        Start-Client $shape
        Start-Server $runVolume $Cpus (Get-ServerCpuSet $Cpus) $MemoryMegabytes $SwapMegabytes $DiskMegabytesPerSecond $shape
        Set-NetworkLimit
        $checks = Test-Limits $seed
        Write-LinuxFile $checksFile ($checks | ConvertTo-Json -Depth 4)
        Start-Sampler

        foreach ($name in $Scenarios) {
            Write-Step "Scenario $name"
            if ($name -eq "chat") {
                Invoke-Chat $ChatLevels $ChatStepSeconds "chat"
            }
            else {
                $entry = $plan[$name]
                $environment = @{ LEVELS = $entry.Levels; STEP_SECONDS = $entry.Step }
                foreach ($key in $common.Keys) { $environment[$key] = $common[$key] }
                foreach ($key in $entry.Environment.Keys) { $environment[$key] = $entry.Environment[$key] }
                Invoke-K6 $entry.Script $environment $name
            }
            Test-ServerAlive $name
        }
        if ($SoakMinutes -gt 0) {
            Write-Step "Endurance: $SoakPeople people for $SoakMinutes minutes"
            $soakEnvironment = @{ LEVELS = $SoakPeople; STEP_SECONDS = $SoakMinutes * 60; SUMMARY_NAME = "soak"; MIXED_POLL_SECONDS = $MixedPollSeconds; CHAT_SEND_SECONDS = 30 }
            foreach ($key in $common.Keys) { $soakEnvironment[$key] = $common[$key] }
            Invoke-K6 "mixed.js" $soakEnvironment "soak"
            Test-ServerAlive "soak"
        }
    }

    Write-Step "Reading the results"
    # The journal is read first: the containers go away at the end even when reading the other results fails.
    $serverLog = Read-ServerLog
    if (-not $ReadOnly) { Invoke-Logged $dockerLog @("cp", "${serverName}:/tmp/samples.csv", (Join-Path $out "samples.csv")) | Out-Null }
    $samples = Read-Samples
    $scenarioResults = [ordered]@{}
    foreach ($name in $Scenarios) {
        if ($name -eq "chat") {
            $rows = Read-Chat "chat" $samples
            $scenarioResults.chat = [ordered]@{ bestLevel = Get-BestLevel $rows "deliveryP95Ms" $ChatTargetMilliseconds; levels = $rows }
            continue
        }
        $entry = $plan[$name]
        $rows = Read-SteppedScenario $name $entry.Levels $entry.Step $samples
        $best = switch ($name) {
            "signin" { Get-BestLevel $rows "signin_ms_p95" 5000 }
            "upload" { $null }
            "download" { $null }
            "mixed" { Get-BestLevel $rows "browseP95Ms" }
            "sharing" { Get-BestLevel $rows "linkPageP95Ms" }
            default { Get-BestLevel $rows }
        }
        $scenarioResults[$name] = [ordered]@{ bestLevel = $best; levels = $rows }
    }
    if ($SoakMinutes -gt 0) {
        $soakRows = Read-SteppedScenario "soak" "$SoakPeople" ($SoakMinutes * 60) $samples
        $soakStart = [double]((Get-Content (Join-Path $out "soak-summary.json") -Raw | ConvertFrom-Json).setup_data.start)
        $soakSamples = @($samples | Where-Object { $_.Time -ge $soakStart -and $_.Time -le $soakStart + $SoakMinutes * 60000 })
        $tenth = [Math]::Max(1, [int]($soakSamples.Count / 10))
        $scenarioResults.soak = [ordered]@{
            bestLevel = $null; levels = $soakRows
            rssFirstTenthMB = [Math]::Round((($soakSamples | Select-Object -First $tenth | Measure-Object Rss -Average).Average) / 1024, 0)
            rssLastTenthMB = [Math]::Round((($soakSamples | Select-Object -Last $tenth | Measure-Object Rss -Average).Average) / 1024, 0)
            anonFirstTenthMB = [Math]::Round((($soakSamples | Select-Object -First $tenth | Measure-Object Anon -Average).Average) / 1MB, 0)
            anonLastTenthMB = [Math]::Round((($soakSamples | Select-Object -Last $tenth | Measure-Object Anon -Average).Average) / 1MB, 0)
        }
    }
    $allRss = @($samples | Measure-Object Rss -Maximum -Average)
    $results = [ordered]@{
        profile = $ProfileName
        date = (Get-Date).ToString("yyyy-MM-dd")
        version = (Get-Content (Join-Path $publishDirectory "version.txt") -Raw).Trim()
        limits = [ordered]@{ cpus = $Cpus; cpuSet = Get-ServerCpuSet $Cpus; memoryMB = $MemoryMegabytes; swapMB = $SwapMegabytes; diskMBps = $DiskMegabytesPerSecond; networkMbps = $NetworkMegabitsPerSecond }
        checks = $checks
        memory = [ordered]@{
            rssPeakMB = if ($samples.Count) { [Math]::Round($allRss[0].Maximum / 1024, 0) } else { $null }
            cgroupPeakMB = if ($samples.Count) { [Math]::Round((($samples | Measure-Object Memory -Maximum).Maximum) / 1MB, 0) } else { $null }
            oomKills = if ($samples.Count) { ($samples | Measure-Object Oom -Maximum).Maximum } else { $null }
        }
        serverLog = $serverLog
        crashes = $script:crashes
        scenarios = $scenarioResults
        minutes = [Math]::Round(((Get-Date) - $runStart).TotalMinutes, 1)
    }
    Write-LinuxFile (Join-Path $out "results.json") ($results | ConvertTo-Json -Depth 8)
    Write-Summary $results
    Write-Host "`nResults: $out" -ForegroundColor Green
}
finally {
    if (-not $ReadOnly) {
        Remove-Container $serverName
        Remove-Container $clientName
        Invoke-Logged $dockerLog @("volume", "rm", "-f", $runVolume) | Out-Null
        if ($RemoveAll) {
            Invoke-Logged $dockerLog @("volume", "rm", "-f", $templateVolume) | Out-Null
            Invoke-Logged $dockerLog @("network", "rm", $NetworkName) | Out-Null
            Invoke-Logged $dockerLog @("image", "rm", $ServerImage) | Out-Null
        }
    }
}
