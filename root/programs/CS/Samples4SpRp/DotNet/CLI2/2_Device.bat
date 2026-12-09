@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       Japanese explanations are in ..\..\README.md (section 4.6).
rem
rem SpRp_CLI2 device (#762): Device Authorization Grant (RFC 8628). Open the printed URL in a browser, sign in and allow.
rem Usage: 2_Device.bat

setlocal
set OUT=%~dp0SpRp_CLI2\bin\Debug\net10.0

if not exist "%OUT%\SpRp_CLI2.dll" (
    echo [ERROR] Not built: %OUT%\SpRp_CLI2.dll
    echo         Run 1_Build.bat first.
    set RC=1
    goto :end
)

dotnet "%OUT%\SpRp_CLI2.dll" device
set RC=%ERRORLEVEL%

:end
pause
endlocal & exit /b %RC%
