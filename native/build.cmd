@echo off
setlocal
pushd "%~dp0" || exit /b 1
if not defined VSCMD_VER (
    for /f "usebackq tokens=*" %%I in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%I"
)
if not defined VSCMD_VER call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -no_logo -arch=x64 -host_arch=x64 || exit /b 1
set "OPTS=/nologo /std:c++20 /utf-8 /permissive- /O2 /MT /W4 /WX /EHsc /guard:cf"
set "LIBS=audioeng.lib AudioBaseProcessingObject.lib AudioMediaTypeCRT.lib legacy_stdio_definitions.lib Ole32.lib Advapi32.lib Uuid.lib"
cl %OPTS% /LD MixDeckMic.cpp /link /DEF:MixDeckMic.def /DYNAMICBASE /NXCOMPAT /guard:cf /OUT:MixDeckMic.dll %LIBS% || exit /b 1
cl %OPTS% Smoke.cpp /link /guard:cf /OUT:Smoke.exe %LIBS% || exit /b 1
Smoke.exe || exit /b 1
popd

