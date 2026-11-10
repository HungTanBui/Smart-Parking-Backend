@echo off
title Smart Parking - Test and Code Coverage Runner
echo =====================================================================
echo    SMART PARKING SYSTEM - UNIT TEST AND CODE COVERAGE (TARGET: 90%+)
echo =====================================================================
echo.

cd /d "%~dp0"

echo [1/3] Don dep ket qua test va bao cao cu...
rmdir /s /q TestResults 2>nul
rmdir /s /q CoverageReport 2>nul

echo.
echo [2/3] Dang chay tat ca Unit Tests va thu thap Code Coverage (Coverlet)...
dotnet test tests/SmartParking.Parking.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults/Parking -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=cobertura,opencover
if %ERRORLEVEL% NEQ 0 (
    echo [LOI] Co test case trong SmartParking.Parking.Tests that bai!
    exit /b %ERRORLEVEL%
)

dotnet test tests/SmartParking.Vehicle.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults/Vehicle -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=cobertura,opencover
if %ERRORLEVEL% NEQ 0 (
    echo [LOI] Co test case trong SmartParking.Vehicle.Tests that bai!
    exit /b %ERRORLEVEL%
)

dotnet test tests/SmartParking.Identity.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults/Identity -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=cobertura,opencover
if %ERRORLEVEL% NEQ 0 (
    echo [LOI] Co test case trong SmartParking.Identity.Tests that bai!
    exit /b %ERRORLEVEL%
)

dotnet test tests/SmartParking.Session.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults/Session -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=cobertura,opencover
if %ERRORLEVEL% NEQ 0 (
    echo [LOI] Co test case trong SmartParking.Session.Tests that bai!
    exit /b %ERRORLEVEL%
)

dotnet test tests/SmartParking.Payment.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults/Payment -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=cobertura,opencover
if %ERRORLEVEL% NEQ 0 (
    echo [LOI] Co test case trong SmartParking.Payment.Tests that bai!
    exit /b %ERRORLEVEL%
)

dotnet test tests/SmartParking.Notification.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults/Notification -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=cobertura,opencover
if %ERRORLEVEL% NEQ 0 (
    echo [LOI] Co test case trong SmartParking.Notification.Tests that bai!
    exit /b %ERRORLEVEL%
)

echo.
echo [3/3] Dang tao bao cao HTML truc quan (ReportGenerator)...
set REPORTGEN_EXE=reportgenerator
where reportgenerator >nul 2>nul
if %ERRORLEVEL% NEQ 0 (
    if exist "%USERPROFILE%\.dotnet\tools\reportgenerator.exe" (
        set REPORTGEN_EXE="%USERPROFILE%\.dotnet\tools\reportgenerator.exe"
    ) else (
        echo [THONG BAO] Chua cai dat tool 'reportgenerator'. Dang tien hanh cai dat global...
        dotnet tool install --global dotnet-reportgenerator-globaltool
        set REPORTGEN_EXE="%USERPROFILE%\.dotnet\tools\reportgenerator.exe"
    )
)

%REPORTGEN_EXE% -reports:"./TestResults/**/coverage.cobertura.xml" -targetdir:"./CoverageReport" -reporttypes:"Html;TextSummary" -assemblyfilters:"-SmartParking.Shared.Grpc;-*.Infrastructure;-*.Persistence;-SmartParking.Vehicle.API;-Microsoft.*" -classfilters:"-*Migration*;-*DbContextModelSnapshot*;-*Program*;-*DependencyInjection*;-*ExceptionHandlingMiddleware*;-*ErrorExceptionHandler*;-*OpenApiXmlCommentSupport*;-*Flexible*;-*Generated*;-*ApiControllerBase*;-*.Entities.*;-*.DTOs.*;-*Dto*;-*Request*;-*Response*;-*Result*;-*Resources*;-*ErrorMessage*;-*ErrorDetail*" -filefilters:"-*.generated.cs"

echo.
echo =====================================================================
echo               KET QUA TONG QUAN CODE COVERAGE
echo =====================================================================
if exist ".\CoverageReport\Summary.txt" (
    type .\CoverageReport\Summary.txt
)
echo =====================================================================
echo [HOAN TAT] Chi tiet bao cao HTML duoc luu tai:
echo           %~dp0CoverageReport\index.html
echo =====================================================================
