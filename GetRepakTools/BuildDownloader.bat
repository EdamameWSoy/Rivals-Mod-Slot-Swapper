@echo off
rem Builds release\GetRepakTools.exe, the separate tool downloader for GitHub
cd /d "%~dp0"
if not exist release mkdir release
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /win32icon:files\icon.ico /out:release\GetRepakTools.exe /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll files\ToolDownloader.cs || (echo Build failed. & pause & exit /b 1)
echo Built release\GetRepakTools.exe
pause
