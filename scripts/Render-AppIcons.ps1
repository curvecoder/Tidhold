<#
.SYNOPSIS
Draws the icons of the installable app (ADR 0035) from web/public/favicon.svg into web/public/icons, with a local
Chrome or Edge in headless mode.

.DESCRIPTION
Run again only when the logo changes, then commit the PNG files. The build does not draw them, so building the interface
needs no browser. The "any" icons keep the rounded square of the logo on a transparent background. The maskable icon and
the Apple touch icon fill the whole square, because the phone cuts its own shape and iOS paints transparency black.
#>
[CmdletBinding()]
param (
    [string]$Browser = ""
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$public = Join-Path $root "web\public"
$icons = Join-Path $public "icons"
New-Item -ItemType Directory -Force $icons | Out-Null

if (-not $Browser) {
    $Browser = @(
        "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
        "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Browser) { throw "No Chrome or Edge found. Pass -Browser with the path of a Chromium browser." }

$logo = Get-Content (Join-Path $public "favicon.svg") -Raw
# The logo's mark sits inside the central 80% circle that every maskable shape keeps, so only the corners change.
$fullBleed = $logo -replace ' rx="[^"]*"', ''

$work = Join-Path ([System.IO.Path]::GetTempPath()) "tidhold-icons-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $work | Out-Null
try {
    $targets = @(
        @{ Name = "icon-192.png"; Size = 192; Svg = $logo },
        @{ Name = "icon-512.png"; Size = 512; Svg = $logo },
        @{ Name = "maskable-512.png"; Size = 512; Svg = $fullBleed },
        @{ Name = "apple-touch-icon.png"; Size = 180; Svg = $fullBleed }
    )
    foreach ($target in $targets) {
        $size = $target.Size
        $page = Join-Path $work "$($target.Name).html"
        $svg = $target.Svg -replace '<svg ', "<svg width=`"$size`" height=`"$size`" "
        Set-Content -Path $page -Encoding utf8 -Value "<!doctype html><html><body style=`"margin:0;background:transparent`">$svg</body></html>"
        $output = Join-Path $icons $target.Name
        # Started as a process: Chrome writes harmless notices to its error stream, which Windows PowerShell would turn
        # into a terminating error under ErrorActionPreference Stop.
        $arguments = @(
            "--headless=new", "--disable-gpu", "--hide-scrollbars", "--default-background-color=00000000",
            "--window-size=$size,$size", "--screenshot=`"$output`"", "--user-data-dir=`"$(Join-Path $work 'profile')`"",
            ([System.Uri]$page).AbsoluteUri
        )
        Start-Process -FilePath $Browser -ArgumentList $arguments -Wait -NoNewWindow -RedirectStandardError (Join-Path $work "browser.log")
        if (-not (Test-Path $output)) { throw "The browser did not write $output." }
        Write-Host "Wrote $output"
    }
}
finally {
    # Chrome may still hold its profile for a moment. A temporary folder left behind is harmless.
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
