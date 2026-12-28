@echo off
rem Builds ModSlotSwapper.exe next to this file, using tools that come with Windows.
rem The first build downloads retoc and the Rivals tool so they can be built into the app.
cd /d "%~dp0"
set "SYS=%SystemRoot%\System32"
if not exist bundle mkdir bundle

if not exist bundle\retoc.zip "%SYS%\curl.exe" -fL -o bundle\retoc.zip https://github.com/trumank/retoc/releases/download/v0.1.5/retoc_cli-x86_64-pc-windows-msvc.zip
"%SYS%\certutil.exe" -hashfile bundle\retoc.zip SHA256 | "%SYS%\findstr.exe" /i cc036b06ad3bdcf7003690b00d82719980c374e48a95bf0654f9959148d263aa >nul || (del bundle\retoc.zip 2>nul & echo The retoc download failed or did not match its checksum. & pause & exit /b 1)

if not exist bundle\rivals.zip "%SYS%\curl.exe" -fL -o bundle\rivals.zip https://github.com/natimerry/repak-rivals/releases/download/v4.3.0/retoc-rivals-cli-x86_64-pc-windows-msvc.zip
"%SYS%\certutil.exe" -hashfile bundle\rivals.zip SHA256 | "%SYS%\findstr.exe" /i 5a476647948c238c7eeaa20f319fd07c03a81263987f67f33de2b508dc5dbc36 >nul || (del bundle\rivals.zip 2>nul & echo The Rivals tool download failed or did not match its checksum. & pause & exit /b 1)

"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:files\icon.ico /resource:files\skin_names.json,skin_names.json /resource:bundle\retoc.zip,retoc.zip /resource:bundle\rivals.zip,rivals.zip /out:ModSlotSwapper.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll files\ModSlotSwapper.cs files\Theme.cs || (echo Build failed. Close Mod Slot Swapper if it is open. & pause & exit /b 1)
echo Built ModSlotSwapper.exe
if not "%~1"=="nopause" pause
