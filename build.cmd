@echo off
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /target:winexe /codepage:65001 /out:NetDesk.exe /resource:checks.ps1 /resource:vendor/public_suffix_list.dat,suffixes /resource:vendor/zxing.dll,zxing.dll /reference:vendor/zxing.dll *.cs
exit /b %errorlevel%
