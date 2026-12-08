@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       Japanese explanations are in README.md.
rem
rem Starts App_Blazor (Blazor WebAssembly dev server) on http://localhost:5174 (#573).
rem The URL is given here, because Properties\launchSettings.json is ignored by the repository's .gitignore
rem (it may not exist after a clone).
rem The resource server (CS\Samples4NetCore\Backend\ASPNETWebService) must be running on https://localhost:44335.
rem Usage: StartUp.bat   (stop with Ctrl+C)

setlocal
pushd "%~dp0"

netstat -ano | findstr /r /c:":5174 .*LISTENING" >nul
if not errorlevel 1 (
    echo [ERROR] Port 5174 is already in use. Stop the other app first.
    set RC=1
    goto :end
)

echo === App_Blazor : http://localhost:5174 ===
echo   Resource server must be running: https://localhost:44335/api/batchupdate/test
echo.
set ASPNETCORE_ENVIRONMENT=Development
dotnet run --no-launch-profile --urls http://localhost:5174
set RC=%ERRORLEVEL%

:end
popd
pause
endlocal & exit /b %RC%
