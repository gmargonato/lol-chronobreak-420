@echo off
setlocal
rem Development mode: rebuilds and reopens the launcher whenever a code or layout file is saved.
cd /d "%~dp0Launcher" || exit /b 1
dotnet watch --no-hot-reload
