@echo off
setlocal
cd /d "%~dp0Server\GameServerConsole\bin\Debug\net8.0"
"C:\Program Files\dotnet\dotnet.exe" "%~dp0Runtime\Server\GameServerConsole.dll" --config "%~dp0Settings\GameInfo.json" --config-gameserver "%~dp0Settings\GameServerSettings.json"
if errorlevel 1 pause