@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:MouseJigglerPro.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll MouseJigglerPro.cs
if errorlevel 1 (echo Build failed.) else (echo Done: MouseJigglerPro.exe)
pause
