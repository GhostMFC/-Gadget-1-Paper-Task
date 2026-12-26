@echo off
setlocal
cd /d "%~dp0"
set "BUILD=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if not exist "%BUILD%" set "BUILD=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"
if not exist "%BUILD%" (
  echo Cannot find .NET Framework MSBuild.exe.
  exit /b 1
)
set "STAGE=%TEMP%\PaperTask-build-%RANDOM%-%RANDOM%"
"%BUILD%" PaperTaskWidget.csproj /nologo /v:minimal /p:Stage="%STAGE%"
if errorlevel 1 exit /b 1
copy /y "%STAGE%\bin\PaperTaskWidget.exe" "%~dp0PaperTaskWidget.exe" >nul
if errorlevel 1 (
  echo Exit Paper Task from the tray and build again.
  exit /b 1
)
echo Built PaperTaskWidget.exe
