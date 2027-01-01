# Compares the public Chrome Web Store page with this repository, both ways: every line of the description
# (store/README.md) and every picture (store/assets/screenshot-*.png). The store has no API for either: they are changed
# by hand in the developer dashboard, so a correction made here alone never reaches the page (three pictures and two lines
# stayed out of date from October to December 2026). Run by publish-store.ps1; an edit in Google's review shows as a
# difference.
# Usage: pwsh -NoProfile -File scripts\check-store-listing.ps1        exit code 0: same, 1: differences listed
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$item = 'fjapmaccbgdfneoccclmlpgknbbfkaco'
# Windows' own curl.exe: Google answers Invoke-WebRequest with its cookie consent page instead of the listing.
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$page = (& "$env:SystemRoot\System32\curl.exe" --silent --show-error --fail --location --max-time 30 "https://chromewebstore.google.com/detail/${item}?hl=en") -join "`n"
if ($LASTEXITCODE) { throw "The store page could not be read (curl exit code $LASTEXITCODE)." }
$start = $page.LastIndexOf("`"$item`",`"https://lh3.googleusercontent.com/")
if ($start -lt 0) { throw 'The store page has changed: the listing was not found in it.' }
$data = $page.Substring($start, $page.IndexOf('</script>', $start) - $start)

$listing = [IO.File]::ReadAllText((Join-Path $root 'store\README.md'))
$description = [regex]::Match($listing, '(?s)### Description\s+```text\r?\n(.*?)\r?\n```').Groups[1].Value
if (-not $description) { throw 'store/README.md: description not found.' }
# This item's video if any, its pictures, then its description as one JSON string: the page also carries the listings of other extensions.
$found = [regex]::Match($data, '\[(?:\[\d+,"https://www\.youtube\.com/[^\]]*\],)?(?:\[\d+,"https://lh3\.googleusercontent\.com/[^\]]*\],?)+\],("(?:[^"\\]|\\.)*")')
if (-not $found.Success) { throw 'The store page has changed: the pictures and the description were not found in it.' }
function Get-Lines([string]$Text) { $Text -split '\r?\n' | ForEach-Object Trim | Where-Object { $_ } }
$here = @(Get-Lines $description)
$there = @(Get-Lines ($found.Groups[1].Value | ConvertFrom-Json))
$differences = @(
    $here | Where-Object { $_ -cnotin $there } | ForEach-Object { "Description, not on the store: $_" }
    $there | Where-Object { $_ -cnotin $here } | ForEach-Object { "Description, only on the store: $_" }
)
if (-not $differences -and ($here -join "`n") -cne ($there -join "`n")) { $differences += 'Description: same lines, in another order.' }

# The store may re-encode the pictures: compared by their look, 160 x 100 points, on the most different block of 10 x 10
# points. The same picture as a poor JPEG gives 2, one changed line of small text over 6, a changed headline over 35.
Add-Type -AssemblyName System.Drawing
function Get-Look([byte[]]$Bytes) {
    $image = [Drawing.Image]::FromStream([IO.MemoryStream]::new($Bytes))
    $small = [Drawing.Bitmap]::new(160, 100)
    $graphics = [Drawing.Graphics]::FromImage($small)
    try {
        $graphics.InterpolationMode = 'HighQualityBicubic'
        $graphics.DrawImage($image, 0, 0, 160, 100)
        foreach ($y in 0..99) { foreach ($x in 0..159) { $c = $small.GetPixel($x, $y); $c.R; $c.G; $c.B } }
    } finally { $graphics.Dispose(); $small.Dispose(); $image.Dispose() }
}
function Get-Difference($One, $Other) {
    $blocks = [int[]]::new(160)
    for ($i = 0; $i -lt $One.Count; $i++) {
        $point = [Math]::Floor($i / 3)
        $blocks[[Math]::Floor($point / 1600) * 16 + [Math]::Floor($point % 160 / 10)] += [Math]::Abs($One[$i] - $Other[$i])
    }
    ($blocks | Measure-Object -Maximum).Maximum / 300
}
$client = [Net.Http.HttpClient]::new()
try {
    $published = @([regex]::Matches($found.Value, 'https://lh3\.googleusercontent\.com/[\w-]+').Value | Select-Object -Unique | ForEach-Object {
        [pscustomobject]@{ Name = $_; Look = @(Get-Look $client.GetByteArrayAsync("$_=s1280").GetAwaiter().GetResult()); Known = $false }
    })
} finally { $client.Dispose() }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root 'store\assets') -Filter 'screenshot-*.png') {
    $mine = @(Get-Look ([IO.File]::ReadAllBytes($file.FullName)))
    $same = @($published | Where-Object { (Get-Difference $mine $_.Look) -le 4 })
    if ($same) { $same | ForEach-Object { $_.Known = $true } } else { $differences += "Picture, not on the store: $($file.Name)" }
}
$published | Where-Object { -not $_.Known } | ForEach-Object { $differences += "Picture, only on the store: $($_.Name)" }
if ($differences) {
    Write-Host 'The Chrome Web Store page differs from store/ (developer dashboard, Store listing):' -ForegroundColor Yellow
    $differences | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
    exit 1
}
Write-Host 'The Chrome Web Store page has the description and the pictures of store/.' -ForegroundColor Green
