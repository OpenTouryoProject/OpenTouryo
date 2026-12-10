@echo off
rem NOTE: keep this file pure ASCII (root/programs/11_CODING.md section 4).
rem       Japanese explanations are in ..\..\README.md (section 4.3).
rem
rem Builds SpRp_MVC2 for net10.0 (#762).
rem SpRp_MVC2 does not use the OpenTouryo parts, so the framework does not have to be built first.
rem Usage: 1_Build.bat

setlocal
pushd "%~dp0"

echo === dotnet build ===
dotnet build SpRp_MVC2.sln -nologo
if errorlevel 1 goto :fail

echo.
echo [OK] Built: SpRp_MVC2\bin\Debug\net10.0\SpRp_MVC2.dll
echo      Next: start the IdP stub with the SpRp_MVC2 clients
echo            ^(..\..\container\Stub\StubCompose.ps1, which passes Samples4SpRp.stub.json by default^), then 2_Run.bat.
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
