@echo off
setlocal
cd /d "%~dp0"

set "VERSION=0.1.0"
if not "%~1"=="" set "VERSION=%~1"

call "%~dp0build_task_widget.bat"
if errorlevel 1 exit /b %errorlevel%

set "DIST=%~dp0dist"
if not exist "%DIST%" mkdir "%DIST%"

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command ^
  "$zip = Join-Path '%DIST%' ('PaperTaskWidget-v%VERSION%.zip');" ^
  "if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force };" ^
  "Compress-Archive -LiteralPath '%~dp0PaperTaskWidget.exe','%~dp0run_task_widget.bat','%~dp0README.md','%~dp0LICENSE' -DestinationPath $zip;" ^
  "Write-Host $zip"

exit /b %errorlevel%
