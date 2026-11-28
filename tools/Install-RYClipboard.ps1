[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Low')]
param(
    [ValidatePattern('^v\d+\.\d+\.\d+$')]
    [string]$Version = 'v2.0.1',
    [string]$InstallDirectory = (Join-Path $env:LOCALAPPDATA 'Programs\RYClipboard'),
    [switch]$Launch
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem -or -not [Environment]::Is64BitProcess) {
    throw 'RYClipboard requires Windows x64 and a 64-bit PowerShell process.'
}
$InstallDirectory = [System.IO.Path]::GetFullPath($InstallDirectory)
if ($InstallDirectory.TrimEnd('\') -eq [System.IO.Path]::GetPathRoot($InstallDirectory).TrimEnd('\')) {
    throw 'Choose an application folder, not a drive root.'
}
$historyDirectory = Join-Path $env:LOCALAPPDATA 'QingTie' # Stable history location, retained for upgrades.
if ($InstallDirectory.TrimEnd('\').Equals($historyDirectory.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The history directory is not an application installation directory.'
}
if (-not $PSCmdlet.ShouldProcess($InstallDirectory, "Download and install RYClipboard $Version; launch=$Launch")) { return }

$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnetCommand) { throw 'Install .NET Desktop Runtime 10 x64 first: https://dotnet.microsoft.com/download/dotnet/10.0' }
$runtimeList = & $dotnetCommand.Source --list-runtimes
if ($LASTEXITCODE -ne 0 -or -not ($runtimeList -match '^Microsoft\.WindowsDesktop\.App 10\.')) {
    throw 'Missing .NET Desktop Runtime 10 x64. The plain .NET/ASP.NET runtime is not enough: https://dotnet.microsoft.com/download/dotnet/10.0'
}
$executable = Join-Path $InstallDirectory 'RYClipboard.exe'
$running = Get-Process -Name RYClipboard -ErrorAction SilentlyContinue | Where-Object {
    try { $_.Path -and $_.Path.Equals($executable, [StringComparison]::OrdinalIgnoreCase) } catch { $false }
}
if ($running) { throw 'RYClipboard is running from this folder. Exit it from the system tray, then retry. History will be preserved.' }

$archiveName = 'RYClipboard-' + $Version.Substring(1) + '-win-x64.zip'
$releaseBase = 'https://github.com/ssstry2635/ry-clipboard/releases/download/' + $Version
$tempBase = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath()).TrimEnd('\') + '\'
$workingDirectory = Join-Path $tempBase ('RYClipboard-install-' + [Guid]::NewGuid().ToString('N'))
$oldProgress = $ProgressPreference
$oldSecurityProtocol = [Net.ServicePointManager]::SecurityProtocol
try {
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = $oldSecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    [System.IO.Directory]::CreateDirectory($workingDirectory) | Out-Null
    $archivePath = Join-Path $workingDirectory $archiveName
    $checksumPath = Join-Path $workingDirectory 'SHA256SUMS.txt'
    Invoke-WebRequest -UseBasicParsing -Uri ($releaseBase + '/' + $archiveName) -OutFile $archivePath -TimeoutSec 60
    Invoke-WebRequest -UseBasicParsing -Uri ($releaseBase + '/SHA256SUMS.txt') -OutFile $checksumPath -TimeoutSec 60
    $expected = $null
    foreach ($line in Get-Content -LiteralPath $checksumPath) {
        if ($line -match '^([a-fA-F0-9]{64})\s+\*?(.+)$' -and $matches[2].Trim() -eq $archiveName) { $expected = $matches[1]; break }
    }
    $actual = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash
    if (-not $expected -or -not $actual.Equals($expected, [StringComparison]::OrdinalIgnoreCase)) { throw 'SHA-256 verification failed. No application files were installed.' }

    $unpackDirectory = Join-Path $workingDirectory 'unpacked'
    $unpackRoot = [System.IO.Path]::GetFullPath($unpackDirectory).TrimEnd('\') + '\'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        foreach ($entry in $archive.Entries) {
            $entryPath = [System.IO.Path]::GetFullPath((Join-Path $unpackDirectory $entry.FullName))
            if (-not $entryPath.StartsWith($unpackRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Archive contains a path outside the installation staging folder.' }
        }
    }
    finally { $archive.Dispose() }
    Expand-Archive -LiteralPath $archivePath -DestinationPath $unpackDirectory
    $candidates = @(Get-ChildItem -LiteralPath $unpackDirectory -Filter 'RYClipboard.exe' -Recurse -File)
    if ($candidates.Count -ne 1) { throw 'Release must contain exactly one RYClipboard.exe.' }
    $sourceDirectory = $candidates[0].DirectoryName
    $requiredFiles = @('RYClipboard.exe', 'RYClipboard.dll', 'RYClipboard.deps.json', 'RYClipboard.runtimeconfig.json')
    foreach ($name in $requiredFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $sourceDirectory $name) -PathType Leaf)) { throw "Missing required release file: $name" }
    }
    [System.IO.Directory]::CreateDirectory($InstallDirectory) | Out-Null
    foreach ($name in $requiredFiles) { Copy-Item -LiteralPath (Join-Path $sourceDirectory $name) -Destination (Join-Path $InstallDirectory $name) -Force }
    $instructions = Join-Path $sourceDirectory '使用说明.md'
    if (Test-Path -LiteralPath $instructions) { Copy-Item -LiteralPath $instructions -Destination $InstallDirectory -Force }
    if ($Launch) { Start-Process -FilePath $executable -ArgumentList '--background' -WindowStyle Hidden }
    [PSCustomObject]@{ Version = $Version; Executable = $executable; SHA256 = $actual; Started = [bool]$Launch }
}
finally {
    $ProgressPreference = $oldProgress
    [Net.ServicePointManager]::SecurityProtocol = $oldSecurityProtocol
    # Only remove the GUID staging folder allocated above, never a caller-supplied installation or history folder.
    $resolvedWorking = [System.IO.Path]::GetFullPath($workingDirectory)
    if ($resolvedWorking.StartsWith($tempBase, [StringComparison]::OrdinalIgnoreCase) -and
        [System.IO.Path]::GetFileName($resolvedWorking) -match '^RYClipboard-install-[a-f0-9]{32}$' -and
        (Test-Path -LiteralPath $resolvedWorking)) {
        Remove-Item -LiteralPath $resolvedWorking -Recurse -Force
    }
}
