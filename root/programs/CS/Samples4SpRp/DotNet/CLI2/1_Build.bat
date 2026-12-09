@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       Japanese explanations are in ..\..\README.md (section 4.6).
rem
rem Builds SpRp_CLI2 for net10.0 (#762).
rem SpRp_CLI2 does not use the OpenTouryo parts, so the framework does not have to be built first.
rem Usage: 1_Build.bat

setlocal
pushd "%~dp0"

echo === dotnet build ===
dotnet build SpRp_CLI2.sln -nologo
if errorlevel 1 goto :fail

echo.
echo [OK] Built: SpRp_CLI2\bin\Debug\net10.0\SpRp_CLI2.dll
echo      Next: start the IdP stub with the SpRp_CLI2 client
echo            ^(..\..\container\Stub\StubCompose.ps1, which passes Samples4SpRp.stub.json by default^),
echo            then 2_Device.bat or 3_Pkce.bat.
set RC=0
goto :end

:fail
echo.
echo [NG] Build failed.
set RC=1

:end
popd
pause
endlocal & exit /b %RC%
