# Sums up the silent measurement of a structure-based guard (since 2.46.0): per verdict (garde), then the signals and
# the domains where the words and the structure disagree. Reads the local journal only, changes nothing.
# A call the words hold is counted once, when it is refused: its resend with the accord is left out.
# Usage: pwsh -NoProfile -File scripts\guard-measure.ps1 [-Since 2026-12-22]   (local date)
param([datetime]$Since)
$ErrorActionPreference = 'Stop'
$root = if ($env:NEXUS_JOURNAL_HOME) { Join-Path $env:NEXUS_JOURNAL_HOME 'browser' } else { Join-Path $HOME '.nexus\journal\browser' }
if (-not (Test-Path -LiteralPath $root)) { 'Calls measured: 0'; return }
$lines = @(Get-ChildItem -LiteralPath $root -Recurse -Filter '*.jsonl' | Get-Content | Where-Object { $_ -match '"garde":' } |
    ForEach-Object { try { $_ | ConvertFrom-Json } catch { Write-Warning 'Unreadable line skipped.' } } |
    Where-Object { (-not $PSBoundParameters.ContainsKey('Since') -or ([datetime]$_.ts).ToUniversalTime() -ge $Since.ToUniversalTime()) -and
        ($_.garde -notin 'words', 'both' -or $_.issue -eq 'refus') })
"Calls measured: $($lines.Count)"
$lines | Group-Object garde | Sort-Object Count -Descending | Format-Table @{ n = 'garde'; e = 'Name' }, Count -AutoSize
$lines | Where-Object garde -In 'words', 'structure' | Group-Object garde, signaux, action, app | Sort-Object Count -Descending |
    Select-Object -First 40 | Format-Table Count, @{ n = 'garde, signaux, action, app'; e = 'Name' } -AutoSize
