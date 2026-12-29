@echo off
chcp 65001 >nul
if exist "%~dp0bin\Release\net8.0-windows\InariHomeMenu.exe" goto run_default
if exist "%~dp0bin\Release\net8.0-windows\win-x64\InariHomeMenu.exe" goto run_x64
if exist "%~dp0overlay\bin\Release\net8.0-windows\InariHomeMenu.exe" goto run_parent
echo 未找到 InariHomeMenu.exe，请先编译 overlay 项目。
pause
exit /b 1

:run_default
cd /d "%~dp0bin\Release\net8.0-windows"
goto launch

:run_x64
cd /d "%~dp0bin\Release\net8.0-windows\win-x64"
goto launch

:run_parent
cd /d "%~dp0overlay\bin\Release\net8.0-windows"

:launch
start "" InariHomeMenu.exe
