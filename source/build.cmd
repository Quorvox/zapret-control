@echo off
setlocal
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" ZapretControl.csproj /p:TargetPlatformSdkPath="%WINDIR%" /t:Build /nologo /v:minimal
exit /b %errorlevel%
