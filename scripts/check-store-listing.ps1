# Compares the public Chrome Web Store page with this repository: every line of the description (store/README.md) and
# every picture (store/assets/screenshot-*.png). The store has no API for either: they are changed by hand in the
# developer dashboard, so a correction made here alone never reaches the page (three pictures and two lines stayed out
# of date from October to December 2026). Run by publish-store.ps1; an edit in Google's review shows as a difference.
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
# The page's JSON, its escapes undone.
$plain = [regex]::Replace($data, '\\u([0-9a-fA-F]{4})', { param($m) [string][char][Convert]::ToInt32($m.Groups[1].Value, 16) }).Replace('\"', '"')
$differences = @(foreach ($line in $description -split '\r?\n' | Where-Object { $_.Trim() }) {
    if (-not $plain.Contains($line.Trim())) { "Description, not on the store: $($line.Trim())" }
})

# The store re-encodes the pictures: compared by their look, 32 x 20 points each.
Add-Type -AssemblyName System.Drawing
function Get-Look([IO.Stream]$Stream) {
    $image = [Drawing.Image]::FromStream($Stream)
    $small = [Drawing.Bitmap]::new($image, 32, 20)
    try { foreach ($y in 0..19) { foreach ($x in 0..31) { $c = $small.GetPixel($x, $y); $c.R; $c.G; $c.B } } }
    finally { $small.Dispose(); $image.Dispose() }
}
$client = [Net.Http.HttpClient]::new()
try {
    $published = @([regex]::Matches($data, 'https://lh3\.googleusercontent\.com/[\w-]+').Value | Select-Object -Unique | ForEach-Object {
        , @(Get-Look ([IO.MemoryStream]::new($client.GetByteArrayAsync("$_=s640").GetAwaiter().GetResult())))
    })
} finally { $client.Dispose() }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root 'store\assets') -Filter 'screenshot-*.png') {
    $mine = @(Get-Look ([IO.MemoryStream]::new([IO.File]::ReadAllBytes($file.FullName))))
    $closest = 255
    foreach ($look in $published) {
        $sum = 0
        for ($i = 0; $i -lt $mine.Count; $i++) { $sum += [Math]::Abs($mine[$i] - $look[$i]) }
        $closest = [Math]::Min($closest, $sum / $mine.Count)
    }
    if ($closest -gt 4) { $differences += "Picture, not on the store: $($file.Name)" }
}
if ($differences) {
    Write-Host 'The Chrome Web Store page differs from store/ (developer dashboard, Store listing):' -ForegroundColor Yellow
    $differences | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
    exit 1
}
Write-Host 'The Chrome Web Store page has the description and the pictures of store/.' -ForegroundColor Green
