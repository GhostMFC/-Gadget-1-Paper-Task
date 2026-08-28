@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Cannot find .NET Framework csc.exe.
  exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /out:"%~dp0PaperTaskWidget.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "%~dp0PaperTaskWidget.cs"
exit /b %errorlevel%
