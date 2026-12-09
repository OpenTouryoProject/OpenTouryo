@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       Japanese explanations are in ..\..\README.md (section 4.6).
rem
rem SpRp_CLI2 pkce (#762): Authorization Code + PKCE with a loopback redirect (RFC 8252). The default browser opens;
rem sign in and approve. The response comes back to http://localhost:12345/
rem (must match redirect_uri_code of SpRp_CLI2 in ..\..\container\Stub\Samples4SpRp.stub.json).
rem Usage: 3_Pkce.bat

setlocal
set OUT=%~dp0SpRp_CLI2\bin\Debug\net10.0

if not exist "%OUT%\SpRp_CLI2.dll" (
    echo [ERROR] Not built: %OUT%\SpRp_CLI2.dll
    echo         Run 1_Build.bat first.
    set RC=1
    goto :end
)

dotnet "%OUT%\SpRp_CLI2.dll" pkce
set RC=%ERRORLEVEL%

:end
pause
endlocal & exit /b %RC%
