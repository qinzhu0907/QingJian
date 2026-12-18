@echo off
setlocal
cd /d "%~dp0"
set "TEMP=%CD%"
set "TMP=%CD%"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%FX%\csc.exe" /nologo /codepage:65001 /target:exe /main:Offline /platform:x64 /optimize+ /lib:"%FX%\WPF" /r:WindowsBase.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /resource:Main.xaml,Main.xaml /resource:assets\icon.png,Brand.png /win32manifest:App.manifest /win32icon:App.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /out:SelfTest.exe SelfTest.cs Version.cs QQ.cs Scanner.cs Catalog.cs Batch.cs App.cs Desktop.cs Hotkeys.cs
if errorlevel 1 exit /b 1
SelfTest.exe %*
exit /b %errorlevel%

