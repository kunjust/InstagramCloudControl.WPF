@echo off
echo 正在请求管理员权限...

:: 检查管理员权限
net session >nul 2>&1
if %errorLevel% == 0 (
    :: 已经是管理员，直接运行
    goto :RunApp
)

:: 请求管理员权限
echo 请允许管理员权限...
powershell -Command "Start-Process '%~f0' -Verb RunAs"
exit /b

:RunApp
cd /d "%~dp0"
echo 启动 Instagram 云控系统...
start "" "InstagramCloudControl.WPF.exe"
exit
