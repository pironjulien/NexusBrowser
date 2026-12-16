# Builds the engine into a candidate folder outside the repository and OneDrive (~\.nexus\build\nexus-browser), never
# over a running installation. -Runtime win-x64|win-arm64: Native AOT (the release build, PublishAot in
# native\NexusBrowser.csproj): NexusBrowser.exe compiled ahead of time, no .NET to install and no JIT at start-up, with
# SkiaSharp's native libSkiaSharp.dll beside it (a native library cannot be linked into the executable). Without
# -Runtime: the framework-dependent development build (no C++ linker needed).
param([string]$OutputDirectory, [string]$Runtime)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'runtime.ps1')
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $buildRoot 'candidate' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if ($OutputDirectory.StartsWith([IO.Path]::GetFullPath($repositoryRoot) + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Native build output must stay outside the repository and OneDrive.'
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '.NET 11 SDK is required to build NexusBrowser.' }
if (Test-Path -LiteralPath $OutputDirectory) { Remove-Item -LiteralPath $OutputDirectory -Recurse -Force }
$arguments = @('publish', (Join-Path $repositoryRoot 'native\NexusBrowser.csproj'), '-c', 'Release', '-o', $OutputDirectory, '--nologo')
if ($Runtime) {
    $arguments += @('-r', $Runtime, '-p:DebugType=none')
    # Native AOT finds the C++ linker through vswhere, which is not on PATH outside a developer prompt.
    $installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    if ((Test-Path -LiteralPath $installer) -and ($env:PATH -split ';') -notcontains $installer) { $env:PATH = "$env:PATH;$installer" }
} else {
    $arguments += '-p:PublishAot=false'
}
& dotnet @arguments
if ($LASTEXITCODE) { throw 'Native NexusBrowser build failed.' }
# The stable launcher (launcher\, %LOCALAPPDATA%\NexusBrowser\NexusBrowser.exe once installed) in launcher\ beside the
# engine: compiled ahead of time with -Runtime, else a framework-dependent single file for this PC's architecture.
$launcherOut = Join-Path $OutputDirectory 'launcher'
$launcher = @('publish', (Join-Path $repositoryRoot 'launcher\NexusBrowser.Launcher.csproj'), '-c', 'Release', '-o', $launcherOut, '--nologo', '-p:DebugType=none')
if ($Runtime) { $launcher += @('-r', $Runtime) }
else {
    $hostRid = if (($env:PROCESSOR_ARCHITEW6432, $env:PROCESSOR_ARCHITECTURE) -contains 'ARM64') { 'win-arm64' } else { 'win-x64' }
    $launcher += @('-r', $hostRid, '--self-contained', 'false', '-p:PublishSingleFile=true', '-p:PublishAot=false')
}
& dotnet @launcher
if ($LASTEXITCODE) { throw 'NexusBrowser launcher build failed.' }
if (@(Get-ChildItem -LiteralPath $launcherOut -File).Name -join ',' -ne 'NexusBrowser.exe') { throw "Launcher: one NexusBrowser.exe expected in $launcherOut." }
$candidate = Join-Path $OutputDirectory 'NexusBrowser.exe'
if ($Runtime) {
    # Compiled ahead of time: no managed assembly beside the executable, Skia's native library next to it.
    if (Get-ChildItem -LiteralPath $OutputDirectory -Filter *.dll | Where-Object Name -ne 'libSkiaSharp.dll') { throw "$Runtime engine was not compiled ahead of time." }
    if (-not (Test-Path -LiteralPath (Join-Path $OutputDirectory 'libSkiaSharp.dll'))) { throw "$Runtime engine: libSkiaSharp.dll missing." }
}
$expected = (Get-Content (Join-Path $repositoryRoot 'VERSION') -Raw).Trim()
# An ARM64 build runs on ARM64 Windows only (an ARM64 PC also runs x64 builds): checked where it can run.
$hostArch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
if ($Runtime -ne 'win-arm64' -or $hostArch -eq 'ARM64') {
    $version = Invoke-Native $candidate @('--version') 30
    if ($version.Code -or $version.Output -ne $expected) { throw "Built engine answers '$($version.Output)', expected $expected." }
} elseif (-not (Test-Path -LiteralPath $candidate)) { throw 'ARM64 engine not built.' }
Write-Host "NexusBrowser $expected built in $OutputDirectory"
