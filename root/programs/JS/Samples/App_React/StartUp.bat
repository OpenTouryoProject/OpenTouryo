@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       The messages in Japanese are written by StartUp.ps1, and the explanations are in README.md.
rem
rem Starts App_React (#573): checks SQL Server, starts the resource server
rem (CS\Samples4NetCore\Backend\ASPNETWebService) in another window if it is not running,
rem then runs App_React (Vite dev server) on http://localhost:5175 in this window
rem (node_modules is installed with npm ci when it is missing or broken).
rem Usage: StartUp.bat   (stop with Ctrl+C)

setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0StartUp.ps1"
set RC=%ERRORLEVEL%
pause
endlocal & exit /b %RC%
