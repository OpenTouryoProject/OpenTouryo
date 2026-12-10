@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       Japanese explanations are in ..\..\..\CS\Samples4SpRp\README.md (section 4.5).
rem
rem Starts SpRp_Blazor2 (Blazor WebAssembly dev server) on http://localhost:5178 (#762).
rem SpRp_Blazor2 does not use the Open Touryo parts: OIDC is done by
rem Microsoft.AspNetCore.Components.WebAssembly.Authentication.
rem The port must be 5178: it is the redirect_uri_code of SpRp_Blazor2 in
rem CS\Samples4SpRp\container\Stub\Samples4SpRp.stub.json.
rem Usage: StartUp.bat   (stop with Ctrl+C)

setlocal
pushd "%~dp0"

netstat -ano | findstr /r /c:":5178 .*LISTENING" >nul
if not errorlevel 1 (
    echo [ERROR] Port 5178 is already in use. Stop the other app first.
    set RC=1
    goto :end
)

echo === SpRp_Blazor2 : http://localhost:5178 ===
echo   IdP stub must be running: https://localhost:44310/.well-known/openid-configuration
echo.
set ASPNETCORE_ENVIRONMENT=Development
dotnet run --no-launch-profile --urls http://localhost:5178
set RC=%ERRORLEVEL%

:end
popd
pause
endlocal & exit /b %RC%
