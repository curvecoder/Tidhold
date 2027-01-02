<#
.SYNOPSIS
Draws the icons of the installable app (ADR 0035) from web/public/favicon.svg, and those of Tidhold Sync from the two
drawings of src/Tidhold.Sync.Desktop/Icons, with a local Chrome or Edge in headless mode.

.DESCRIPTION
Run again only when the logo changes, then commit the PNG files. The build does not draw them, so building the interface
needs no browser. The "any" icons keep the transparent background of the logo. The maskable icon and the Apple touch icon
stand on a light square, because the phone cuts its own shape and iOS paints transparency black.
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
# Set back so that the mark stays inside the central 80% circle that every maskable shape keeps.
$fullBleed = $logo -replace 'viewBox="[^"]*">', 'viewBox="-4 -4 32 32"><rect x="-4" y="-4" width="32" height="32" fill="#f6f6f4"/>'

# Tidhold Sync has a mark of its own: both may be installed on one computer, and the same icon made people open the wrong one.
$syncIcons = Join-Path $root "src\Tidhold.Sync.Desktop\Icons"
$sync = Get-Content (Join-Path $syncIcons "app.svg") -Raw
# Up to 24 pixels the mark is larger, or it would be a dot.
$syncSmall = Get-Content (Join-Path $syncIcons "app-small.svg") -Raw

$work = Join-Path ([System.IO.Path]::GetTempPath()) "tidhold-icons-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $work | Out-Null
try {
    $targets = @(
        @{ Name = "icon-192.png"; Size = 192; Svg = $logo },
        @{ Name = "icon-512.png"; Size = 512; Svg = $logo },
        @{ Name = "maskable-512.png"; Size = 512; Svg = $fullBleed },
        @{ Name = "apple-touch-icon.png"; Size = 180; Svg = $fullBleed },
        @{ Name = "app.png"; Size = 512; Svg = $sync; Folder = $syncIcons }
    )
    $icoSizes = 16, 24, 32, 48, 64, 128, 256
    $targets += $icoSizes | ForEach-Object { @{ Name = "ico-$_.png"; Size = $_; Svg = $(if ($_ -le 24) { $syncSmall } else { $sync }); Folder = $work } }
    foreach ($target in $targets) {
        $size = $target.Size
        $page = Join-Path $work "$($target.Name).html"
        $svg = $target.Svg -replace '<svg ', "<svg width=`"$size`" height=`"$size`" "
        Set-Content -Path $page -Encoding utf8 -Value "<!doctype html><html><body style=`"margin:0;background:transparent`">$svg</body></html>"
        $folder = if ($target.Folder) { $target.Folder } else { $icons }
        $output = Join-Path $folder $target.Name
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

    # An .ico file is a list of places followed by the images, which may be PNG files.
    $images = $icoSizes | ForEach-Object { , [System.IO.File]::ReadAllBytes((Join-Path $work "ico-$_.png")) }
    $ico = Join-Path $syncIcons "app.ico"
    $writer = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($ico))
    try {
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$icoSizes.Count)
        $offset = 6 + 16 * $icoSizes.Count
        for ($index = 0; $index -lt $icoSizes.Count; $index++) {
            # 256 is written as 0: the field holds one byte.
            $side = [byte]($icoSizes[$index] % 256)
            $writer.Write($side); $writer.Write($side); $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]32)
            $writer.Write([uint32]$images[$index].Length); $writer.Write([uint32]$offset)
            $offset += $images[$index].Length
        }
        $images | ForEach-Object { $writer.Write([byte[]]$_) }
    }
    finally { $writer.Dispose() }
    Write-Host "Wrote $ico"
}
finally {
    # Chrome may still hold its profile for a moment. A temporary folder left behind is harmless.
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
