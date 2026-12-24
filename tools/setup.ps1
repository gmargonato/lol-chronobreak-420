# Prepares a fresh clone or worktree: creates local settings and builds the server into Runtime\Server.
# Existing settings are never overwritten. Use -NoClient in a worktree, which has no game client.
param([switch]$NoClient, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$utf8 = New-Object System.Text.UTF8Encoding $false
foreach ($name in 'GameInfo', 'GameServerSettings') {
    $target = Join-Path $root "Settings\$name.json"
    if (Test-Path $target) { Write-Host "Kept $target"; continue }
    $text = [IO.File]::ReadAllText((Join-Path $root "Settings\$name.example.json"))
    $text = $text.Replace('__ROOT__', $root.Replace('\', '/'))
    if ($NoClient) {
        $text = $text.Replace('"autoStartClient": true', '"autoStartClient": false').Replace('"syncDravenHud": true', '"syncDravenHud": false')
    }
    [IO.File]::WriteAllText($target, $text, $utf8)
    Write-Host "Created $target"
}
# run.bat uses this folder as its working directory.
New-Item -ItemType Directory -Force (Join-Path $root 'Server\GameServerConsole\bin\Debug\net8.0') | Out-Null
if (-not $SkipBuild) {
    dotnet build (Join-Path $root 'Server\GameServerConsole\GameServerConsole.csproj') -c Debug -o (Join-Path $root 'Runtime\Server') -p:NuGetAudit=false -v q
    exit $LASTEXITCODE
}
