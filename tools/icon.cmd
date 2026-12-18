@echo off
setlocal
cd /d "%~dp0.."
if not exist "build" mkdir "build"
set "TEMP=%CD%\build"
set "TMP=%TEMP%"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /r:System.Drawing.dll /out:build\MakeIcon.exe tools\MakeIcon.cs
if errorlevel 1 exit /b 1
build\MakeIcon.exe assets\icon.png App.ico
exit /b %errorlevel%
