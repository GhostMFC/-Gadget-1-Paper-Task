@echo off
cd /d "%~dp0"
if not exist "%~dp0PaperTaskWidget.exe" call "%~dp0build_task_widget.bat"
if exist "%~dp0PaperTaskWidget.exe" start "" "%~dp0PaperTaskWidget.exe"
