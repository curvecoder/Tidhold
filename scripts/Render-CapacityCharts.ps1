<#
.SYNOPSIS
Draws the charts of docs/operations/capacity.md from the results that scripts/Test-Load.ps1 wrote, as SVG files in
docs/images/capacity.

.DESCRIPTION
Neutral grey for text, axes and comparison series, one accent colour for the reference profile, and a transparent
background, so that the charts read on the light and the dark themes of GitHub. A profile whose results are missing is
left out of the charts that need it.
#>
[CmdletBinding()]
param (
    [string]$ResultsRoot = "",
    [string]$OutputDirectory = "",
    [string]$Accent = "#1f8a70",
    [string]$Neutral = "#8a8f98",
    [string]$Grid = "#8a8f98",
    [int]$Width = 720,
    [int]$Height = 360
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$artifactsRoot = if ($env:ARTIFACTS_ROOT) { $env:ARTIFACTS_ROOT } else { "D:\Claude\Temp" }
if (-not $ResultsRoot) { $ResultsRoot = Join-Path $artifactsRoot "Tidhold\load" }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root "docs\images\capacity" }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$culture = [Globalization.CultureInfo]::InvariantCulture

function Read-Profile ([string]$Name) {
    $file = Join-Path $ResultsRoot "$Name\results.json"
    if (-not (Test-Path $file)) { Write-Warning "No results for $Name ($file)."; return $null }
    return Get-Content $file -Raw | ConvertFrom-Json
}

function Format-Number ([double]$Value) {
    return $Value.ToString("0.##", $culture)
}

function Get-NiceMaximum ([double]$Value) {
    if ($Value -le 0) { return 1 }
    $magnitude = [Math]::Pow(10, [Math]::Floor([Math]::Log10($Value)))
    foreach ($step in @(1, 2, 2.5, 5, 10)) {
        if ($Value -le $step * $magnitude) { return $step * $magnitude }
    }
    return 10 * $magnitude
}

function Get-Escaped ([string]$Text) {
    return [Security.SecurityElement]::Escape($Text)
}

function New-Frame ([string]$Title, [string]$XLabel, [string]$YLabel) {
    $lines = @(
        "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 $Width $Height`" width=`"$Width`" height=`"$Height`" font-family=`"system-ui, -apple-system, Segoe UI, sans-serif`" font-size=`"13`">",
        "<title>$(Get-Escaped $Title)</title>",
        "<text x=`"16`" y=`"24`" font-size=`"15`" font-weight=`"600`" fill=`"$Neutral`">$(Get-Escaped $Title)</text>",
        "<text x=`"$($Width / 2)`" y=`"$($Height - 8)`" text-anchor=`"middle`" fill=`"$Neutral`">$(Get-Escaped $XLabel)</text>",
        "<text transform=`"translate(16 $($Height / 2)) rotate(-90)`" text-anchor=`"middle`" fill=`"$Neutral`">$(Get-Escaped $YLabel)</text>"
    )
    return $lines
}

$plot = @{ Left = 70; Right = 150; Top = 60; Bottom = 52 }

function Get-YAxis ([double]$Maximum, [int]$Right = $plot.Right) {
    $lines = @()
    $plotHeight = $Height - $plot.Top - $plot.Bottom
    for ($tick = 0; $tick -le 4; $tick++) {
        $value = $Maximum * $tick / 4
        $y = $Height - $plot.Bottom - $plotHeight * $tick / 4
        $lines += "<line x1=`"$($plot.Left)`" x2=`"$($Width - $Right)`" y1=`"$y`" y2=`"$y`" stroke=`"$Grid`" stroke-opacity=`"0.25`"/>"
        $lines += "<text x=`"$($plot.Left - 8)`" y=`"$($y + 4)`" text-anchor=`"end`" fill=`"$Neutral`">$(Format-Number $value)</text>"
    }
    return $lines
}

function Get-Y ([double]$Value, [double]$Maximum) {
    $plotHeight = $Height - $plot.Top - $plot.Bottom
    return [Math]::Round($Height - $plot.Bottom - $plotHeight * [Math]::Min($Value, $Maximum) / $Maximum, 1)
}

<#
Lines over categories evenly spaced on the x axis (the load levels). Each series: Name, Points (hashtables X and Y), Accent.
A dashed horizontal line marks the target when one is given. A cap keeps the scale readable when a saturated level answers
in tens of seconds: points above it are drawn on the top edge and a note says so.
#>
function New-LineChart ([string]$File, [string]$Title, [string]$XLabel, [string]$YLabel, $Series, [double]$Target = 0, [string]$TargetLabel = "", [double]$Cap = 0) {
    $series = @($Series | Where-Object { $_ -and @($_.Points).Count -gt 0 })
    if ($series.Count -eq 0) { Write-Warning "Nothing to draw for $File."; return }
    $categories = @($series | ForEach-Object { $_.Points } | ForEach-Object { [double]$_.X } | Sort-Object -Unique)
    $largest = ($series | ForEach-Object { $_.Points } | ForEach-Object { [double]$_.Y } | Measure-Object -Maximum).Maximum
    $maximum = Get-NiceMaximum ([Math]::Max($largest, $Target * 1.2))
    if ($Cap -gt 0 -and $maximum -gt $Cap) { $maximum = $Cap }
    $plotWidth = $Width - $plot.Left - $plot.Right
    $xOf = @{}
    for ($index = 0; $index -lt $categories.Count; $index++) {
        $xOf[$categories[$index]] = [Math]::Round($plot.Left + $(if ($categories.Count -eq 1) { $plotWidth / 2 } else { $plotWidth * $index / ($categories.Count - 1) }), 1)
    }
    $lines = New-Frame $Title $XLabel $YLabel
    $lines += Get-YAxis $maximum
    if ($largest -gt $maximum) {
        $lines += "<text x=`"16`" y=`"42`" font-size=`"12`" fill=`"$Neutral`">Points on the top edge are above $(Format-Number $maximum).</text>"
    }
    foreach ($category in $categories) {
        $lines += "<text x=`"$($xOf[$category])`" y=`"$($Height - $plot.Bottom + 18)`" text-anchor=`"middle`" fill=`"$Neutral`">$(Format-Number $category)</text>"
    }
    if ($Target -gt 0) {
        $y = Get-Y $Target $maximum
        $lines += "<line x1=`"$($plot.Left)`" x2=`"$($Width - $plot.Right)`" y1=`"$y`" y2=`"$y`" stroke=`"$Neutral`" stroke-dasharray=`"2 4`"/>"
        $lines += "<text x=`"$($Width - $plot.Right + 6)`" y=`"$($y + 4)`" fill=`"$Neutral`">$(Get-Escaped $TargetLabel)</text>"
    }
    $dashes = @("", "6 4", "2 3", "10 3 2 3")
    $neutralIndex = 0
    $labelYs = @()
    foreach ($entry in $series) {
        $colour = if ($entry.Accent) { $Accent } else { $Neutral }
        $dash = if ($entry.Accent) { "" } else { $neutralIndex++; $dashes[$neutralIndex % $dashes.Count] }
        $points = @($entry.Points | Sort-Object { [double]$_.X } | ForEach-Object { "$($xOf[[double]$_.X]),$(Get-Y ([double]$_.Y) $maximum)" })
        $dashAttribute = if ($dash) { " stroke-dasharray=`"$dash`"" } else { "" }
        $lines += "<polyline fill=`"none`" stroke=`"$colour`" stroke-width=`"2.5`"$dashAttribute points=`"$($points -join ' ')`"/>"
        foreach ($point in $entry.Points) {
            $lines += "<circle cx=`"$($xOf[[double]$point.X])`" cy=`"$(Get-Y ([double]$point.Y) $maximum)`" r=`"3.5`" fill=`"$colour`"/>"
        }
        $last = @($entry.Points | Sort-Object { [double]$_.X })[-1]
        $labelY = Get-Y ([double]$last.Y) $maximum
        # Labels at the end of the lines must not overlap when two lines end close together.
        while (@($labelYs | Where-Object { [Math]::Abs($_ - $labelY) -lt 14 }).Count -gt 0) { $labelY += 14 }
        $labelYs += $labelY
        $lines += "<text x=`"$($xOf[[double]$last.X] + 8)`" y=`"$($labelY + 4)`" fill=`"$colour`" font-weight=`"600`">$(Get-Escaped $entry.Name)</text>"
    }
    $lines += "</svg>"
    [IO.File]::WriteAllText((Join-Path $OutputDirectory $File), ($lines -join "`n") + "`n")
    Write-Host "Wrote $File"
}

<# Bars per category. Each category: Label, Value, Accent, and an optional Note written above the bar. #>
function New-BarChart ([string]$File, [string]$Title, [string]$XLabel, [string]$YLabel, $Bars) {
    $bars = @($Bars | Where-Object { $_ -and $null -ne $_.Value })
    if ($bars.Count -eq 0) { Write-Warning "Nothing to draw for $File."; return }
    $maximum = Get-NiceMaximum (($bars | ForEach-Object { [double]$_.Value } | Measure-Object -Maximum).Maximum * 1.1)
    $right = 40
    $plotWidth = $Width - $plot.Left - $right
    $slot = $plotWidth / $bars.Count
    $barWidth = [Math]::Min(70, $slot * 0.6)
    $lines = New-Frame $Title $XLabel $YLabel
    $lines += Get-YAxis $maximum $right
    for ($index = 0; $index -lt $bars.Count; $index++) {
        $bar = $bars[$index]
        $colour = if ($bar.Accent) { $Accent } else { $Neutral }
        $x = [Math]::Round($plot.Left + $slot * $index + ($slot - $barWidth) / 2, 1)
        $y = Get-Y ([double]$bar.Value) $maximum
        $barHeight = [Math]::Round($Height - $plot.Bottom - $y, 1)
        $note = if ($bar.Note) { $bar.Note } else { Format-Number ([double]$bar.Value) }
        $lines += "<rect x=`"$x`" y=`"$y`" width=`"$barWidth`" height=`"$barHeight`" fill=`"$colour`" rx=`"2`"/>"
        $lines += "<text x=`"$($x + $barWidth / 2)`" y=`"$($y - 6)`" text-anchor=`"middle`" fill=`"$colour`" font-weight=`"600`">$(Get-Escaped $note)</text>"
        $lines += "<text x=`"$($x + $barWidth / 2)`" y=`"$($Height - $plot.Bottom + 18)`" text-anchor=`"middle`" fill=`"$Neutral`">$(Get-Escaped $bar.Label)</text>"
    }
    $lines += "</svg>"
    [IO.File]::WriteAllText((Join-Path $OutputDirectory $File), ($lines -join "`n") + "`n")
    Write-Host "Wrote $File"
}

function Get-Points ($Run, [string]$Scenario, [string]$Field) {
    if (-not $Run) { return @() }
    $levels = $Run.scenarios.$Scenario.levels
    if (-not $levels) { return @() }
    # A step where most requests failed (the server was stopped) times only the few that passed, which would read as fast.
    return @($levels | Where-Object { $null -ne $_.$Field -and $_.errorRate -lt 0.5 } | ForEach-Object { @{ X = $_.level; Y = $_.$Field } })
}

function Get-LastLevel ($Run, [string]$Scenario) {
    if (-not $Run -or -not $Run.scenarios.$Scenario) { return $null }
    return @($Run.scenarios.$Scenario.levels)[-1]
}

$reference = Read-Profile "reference"
$cpu2 = Read-Profile "cpu-2"
$cpu4 = Read-Profile "cpu-4"
# Sign-ins are drawn from the runs made after the overload fix, which answer 503 beyond the processor's capacity.
$signIn1 = Read-Profile "signin-after"
$signIn2 = Read-Profile "signin-cpu-2-after"
$signIn4 = Read-Profile "signin-cpu-4-after"
$browseLabel = "People browsing at the same time (one page every 5 s)"

New-LineChart "browse-by-cpu.svg" "Browsing by processor count: 95th percentile response time" $browseLabel "Milliseconds" @(
    @{ Name = "1 processor"; Points = Get-Points $reference "browse" "p95Ms"; Accent = $true },
    @{ Name = "2 processors"; Points = Get-Points $cpu2 "browse" "p95Ms" },
    @{ Name = "4 processors"; Points = Get-Points $cpu4 "browse" "p95Ms" }
) 500 "500 ms target" 3000

New-LineChart "browse-by-disk.svg" "Browsing by disk speed: 95th percentile response time" $browseLabel "Milliseconds" @(
    @{ Name = "30 MB/s"; Points = Get-Points $reference "browse" "p95Ms"; Accent = $true },
    @{ Name = "100 MB/s"; Points = Get-Points (Read-Profile "disk-100") "browse" "p95Ms" },
    @{ Name = "no limit"; Points = Get-Points (Read-Profile "disk-unlimited") "browse" "p95Ms" }
) 500 "500 ms target" 3000

New-LineChart "browse-by-memory.svg" "Browsing by memory: 95th percentile response time" $browseLabel "Milliseconds" @(
    @{ Name = "256 MB"; Points = Get-Points (Read-Profile "memory-256") "browse" "p95Ms" },
    @{ Name = "512 MB"; Points = Get-Points $reference "browse" "p95Ms"; Accent = $true },
    @{ Name = "1 GB"; Points = Get-Points (Read-Profile "memory-1024") "browse" "p95Ms" },
    @{ Name = "2 GB"; Points = Get-Points (Read-Profile "memory-2048") "browse" "p95Ms" }
) 500 "500 ms target" 3000

New-LineChart "signin-rate.svg" "Sign-ins: accepted per second" "Sign-ins started per second" "Sign-ins accepted per second" @(
    @{ Name = "1 processor"; Points = Get-Points $signIn1 "signin" "signin_accepted_per_second"; Accent = $true },
    @{ Name = "2 processors"; Points = Get-Points $signIn2 "signin" "signin_accepted_per_second" },
    @{ Name = "4 processors"; Points = Get-Points $signIn4 "signin" "signin_accepted_per_second" }
)

New-LineChart "chat-delivery.svg" "Chat: 95th percentile delivery time" "Open chat tabs" "Milliseconds" @(
    @{ Name = "1 processor"; Points = Get-Points $reference "chat" "deliveryP95Ms"; Accent = $true },
    @{ Name = "2 processors"; Points = Get-Points $cpu2 "chat" "deliveryP95Ms" },
    @{ Name = "4 processors"; Points = Get-Points $cpu4 "chat" "deliveryP95Ms" }
) 1000 "1 s target"

$diskProfiles = [ordered]@{ "30 MB/s" = $reference; "100 MB/s" = (Read-Profile "disk-100"); "no limit" = (Read-Profile "disk-unlimited") }
$diskBars = @()
foreach ($label in $diskProfiles.Keys) {
    $last = Get-LastLevel $diskProfiles[$label] "upload"
    if ($last) { $diskBars += @{ Label = "up, $label"; Value = $last.transferMBps; Accent = ($label -eq "30 MB/s") } }
    $last = Get-LastLevel $diskProfiles[$label] "download"
    if ($last) { $diskBars += @{ Label = "down, $label"; Value = $last.receivedMBps; Accent = ($label -eq "30 MB/s") } }
}
New-BarChart "transfer-by-disk.svg" "Large files: total throughput by disk speed" "Direction and disk limit (8 uploads or 16 downloads at once)" "MB/s" $diskBars

$networkProfiles = [ordered]@{ "10 Mbit/s" = (Read-Profile "network-10"); "100 Mbit/s" = (Read-Profile "network-100"); "1000 Mbit/s" = (Read-Profile "network-1000") }
$networkBars = @()
foreach ($label in $networkProfiles.Keys) {
    $last = Get-LastLevel $networkProfiles[$label] "download"
    # Received bytes rather than completed files: at 10 Mbit/s a 100 MB file takes longer than one step.
    if ($last) { $networkBars += @{ Label = $label; Value = $last.receivedMBps; Accent = $false } }
}
New-BarChart "download-by-network.svg" "Large files: download throughput by network speed" "Network limit (16 downloads at once, disk 30 MB/s, 1 processor)" "MB/s" $networkBars

$memoryProfiles = [ordered]@{ "256 MB" = (Read-Profile "memory-256"); "512 MB" = $reference; "1 GB" = (Read-Profile "memory-1024"); "2 GB" = (Read-Profile "memory-2048") }
$memoryBars = @()
foreach ($label in $memoryProfiles.Keys) {
    $profileResults = $memoryProfiles[$label]
    if ($profileResults) { $memoryBars += @{ Label = $label; Value = $profileResults.memory.rssPeakMB; Accent = ($label -eq "512 MB") } }
}
New-BarChart "memory-peak.svg" "Server memory: highest resident size during the runs" "Memory limit of the container" "MB" $memoryBars
