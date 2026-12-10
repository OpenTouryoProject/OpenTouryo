@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       The messages in Japanese are written by StartUp.ps1, and the explanations are in README.md.
rem
rem Starts App_Flutter (#573): checks SQL Server, starts the resource server
rem (CS\Samples4NetCore\Backend\ASPNETWebService) in another window if it is not running,
rem then runs App_Flutter (flutter run -d web-server --release) on http://localhost:5176 in this window
rem (the Flutter SDK is required; the first build takes a minute or two).
rem Usage: StartUp.bat   (stop with Ctrl+C)

setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0StartUp.ps1"
set RC=%ERRORLEVEL%
pause
endlocal & exit /b %RC%
