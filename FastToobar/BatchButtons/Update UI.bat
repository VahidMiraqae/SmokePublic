@echo off
set buildDir=C:\Users\Vahid\Desktop\notes\V2\sources\UIBuild\CurrentVersions
rmdir "%buildDir%" /s /q
mkdir "%buildDir%""

echo Current
echo 0 Prod
echo 1 Dev
echo.
echo PV
echo 2 Prod
echo 3 Dev
set /P n=choose:
if "%n%" equ "0" ( set wwwRoot=\\192.168.1.153\Shared\Releases\Production\wwwroot)
if "%n%" equ "1" ( set wwwRoot=\\192.168.1.153\Shared\Releases\Development\wwwroot)
if "%n%" equ "2" ( set wwwRoot=\\192.168.1.153\Shared\ReleasesPV\Production\wwwroot)
if "%n%" equ "3" ( set wwwRoot=\\192.168.1.153\Shared\ReleasesPV\Development\wwwroot)

robocopy "%wwwRoot%" "%buildDir%" /e /mt:12 > nul

echo *** finished copying to build

robocopy "%buildDir%" "C:\Users\Vahid\source\repos\RTProSLWeb\RTProSL.Presentation\wwwroot" /e /mt:12 > nul

echo *** finished copying to wwwroot

timeout 3