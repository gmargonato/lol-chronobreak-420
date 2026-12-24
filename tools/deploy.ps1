# Builds the server into this folder's Runtime\Server and keeps Runtime small:
# one previous build (Runtime\Server-previous) and server logs from the last 7 days.
# -Restore puts the previous build back instead of building.
param([switch]$Restore)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$live = Join-Path $root 'Runtime\Server'
$previous = Join-Path $root 'Runtime\Server-previous'
$logDays = 7

$running = Get-CimInstance Win32_Process | Where-Object {
    $_.Name -in 'dotnet.exe', 'GameServerConsole.exe' -and $_.CommandLine -and
    $_.CommandLine.Replace('/', '\').IndexOf("$live\GameServerConsole", [StringComparison]::OrdinalIgnoreCase) -ge 0
}
if ($running) { Write-Host 'The server is running. Close the match and its server first.'; exit 1 }

# Copies everything except logs, and removes files the source does not have.
function Copy-Build($from, $to) {
    robocopy $from $to /MIR /XD Logs InPackets OutPackets /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copy from $from to $to failed (robocopy $LASTEXITCODE)" }
}

if ($Restore) {
    if (-not (Test-Path "$previous\GameServerConsole.dll")) { Write-Host 'There is no previous build.'; exit 1 }
    Copy-Build $previous $live
    Write-Host 'Previous build restored.'
    exit 0
}

# Build elsewhere first, so a failed build changes neither the live server nor the previous build.
$new = Join-Path $root 'Runtime\Server-new'
if (Test-Path $new) { Remove-Item $new -Recurse -Force }
dotnet build (Join-Path $root 'Server\GameServerConsole\GameServerConsole.csproj') -c Debug -o $new -p:NuGetAudit=false -v q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) {
    if (Test-Path $new) { Remove-Item $new -Recurse -Force }
    Write-Host 'Build failed. The live server was not changed.'
    exit 1
}
if (Test-Path "$live\GameServerConsole.dll") { Copy-Build $live $previous }
Copy-Build $new $live
Remove-Item $new -Recurse -Force

$branch = (git -C $root branch --show-current 2>$null)
$commit = (git -C $root rev-parse --short HEAD 2>$null)
$stamp = Get-Date -Format 'yyyy-MM-dd HH:mm'
Set-Content -Path (Join-Path $live 'build-info.txt') -Value "$branch @ $commit ($stamp)" -Encoding UTF8

if (Test-Path "$live\Logs") {
    Get-ChildItem "$live\Logs" -File | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$logDays) } | Remove-Item -Force
}
Get-ChildItem (Join-Path $root 'Runtime') -Directory | Where-Object { $_.Name -notin 'Server', 'Server-previous', 'Logs' } |
    ForEach-Object { Write-Warning "Unexpected folder, delete it if it is an old backup: $($_.FullName)" }
Write-Host 'Server deployed.'
exit 0
