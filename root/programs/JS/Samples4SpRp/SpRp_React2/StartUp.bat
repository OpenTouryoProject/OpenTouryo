@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       Japanese explanations are in ..\..\..\CS\Samples4SpRp\README.md (section 4.4).
rem
rem Starts SpRp_React2 (Vite dev server) on http://localhost:5177 (#762).
rem SpRp_React2 does not use the Open Touryo parts: OIDC is done by oidc-client-ts.
rem The port must be 5177: it is the redirect_uri_code of SpRp_React2 in
rem CS\Samples4SpRp\container\Stub\Samples4SpRp.stub.json (strictPort is set in vite.config.ts).
rem node_modules is (re)installed with npm ci when it is missing or broken.
rem Usage: StartUp.bat   (stop with Ctrl+C)

setlocal
pushd "%~dp0"

netstat -ano | findstr /r /c:":5177 .*LISTENING" >nul
if not errorlevel 1 (
    echo [ERROR] Port 5177 is already in use. Stop the other app first.
    set RC=1
    goto :end
)

set NEED_CI=0
if not exist node_modules set NEED_CI=1
if exist node_modules if not exist node_modules\vite\bin\vite.js (
    echo [WARN] node_modules is broken ^(node_modules\vite\bin\vite.js is missing^). Reinstalling.
    set NEED_CI=1
)

if "%NEED_CI%"=="1" (
    echo === npm ci ^(installs exactly what package-lock.json says^) ===
    call npm ci
    if errorlevel 1 (
        echo [ERROR] npm ci failed.
        set RC=1
        goto :end
    )
)

echo === SpRp_React2 : http://localhost:5177 ===
echo   IdP stub must be running: https://localhost:44310/.well-known/openid-configuration
echo.
call npm run dev
set RC=%ERRORLEVEL%

:end
popd
pause
endlocal & exit /b %RC%
