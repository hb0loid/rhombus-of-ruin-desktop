@echo off
rem Needs Visual Studio 2022 (or Build Tools) with C++ and the .NET Framework that comes with Windows.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if not defined VS echo Visual Studio C++ tools not found & exit /b 1
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
if not exist out\obj mkdir out\obj
cl /nologo /O2 /MT /W3 /D_CRT_SECURE_NO_WARNINGS /Foout\obj\ src\lean.c /LD /Fe:out\obj\version.dll /link /IMPLIB:out\obj\version.lib user32.lib advapi32.lib || exit /b 1
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:out\RhombusLauncher.exe /resource:src\patches.txt,patches.txt /resource:out\obj\version.dll,version.dll /resource:src\RhombusLean.ini,RhombusLean.ini /r:System.Windows.Forms.dll /r:System.Drawing.dll src\Launcher.cs src\Keys.cs src\Paks.cs || exit /b 1
echo Done: out\RhombusLauncher.exe
