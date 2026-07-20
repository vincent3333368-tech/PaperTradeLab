@echo off
chcp 65001 >nul
set "PIDFILE=%~dp0papertrade.pid"
if exist "%PIDFILE%" (
  set /p PAPERTRADE_PID=<"%PIDFILE%"
  taskkill /PID %PAPERTRADE_PID% /F >nul 2>nul
  del /q "%PIDFILE%" >nul 2>nul
  echo PaperTrade Lab 已停止。
) else (
  echo 没有发现由 PaperTrade Lab 启动的后台服务。
)
pause
