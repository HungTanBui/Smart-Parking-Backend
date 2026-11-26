@echo off
setlocal
title Smart Parking - Test and Code Coverage Runner
echo =====================================================================
echo    SMART PARKING SYSTEM - UNIT TEST AND CODE COVERAGE (TARGET: 90%+)
echo =====================================================================
echo.

cd /d "%~dp0"

taskkill /f /im testhost.exe 2>nul
echo [1/3] Don dep ket qua test va bao cao cu...
rmdir /s /q TestResults 2>nul
rmdir /s /q CoverageReport 2>nul

echo.
echo [2/3] Dang chay tat ca Unit Tests va thu thap Code Coverage (Coverlet)...
rem Chay het moi project roi moi bao loi, de project fail khong lam mat coverage cua cac project sau.
set FAILED=
for %%P in (Parking Vehicle Identity Session Payment Notification Booking Workforce) do (
    dotnet test tests/SmartParking.%%P.Tests --settings coverlet.runsettings --results-directory ./TestResults/%%P --filter "Category!=Performance"
    if errorlevel 1 (
        echo [LOI] Co test case trong SmartParking.%%P.Tests that bai!
        call set FAILED=%%FAILED%% %%P
    )
)

rem Test do toc do (Trait Category=Performance) chay rieng, khong do coverage, vi coverlet lam code cham hon nhieu lan; chay tuan tu de cac test do toc do khong tranh CPU cua nhau.
echo.
echo [2b/3] Dang chay cac test do toc do (khong do coverage)...
for %%P in (Booking Session) do (
    dotnet test tests/SmartParking.%%P.Tests --no-build --filter "Category=Performance" -- xUnit.ParallelizeTestCollections=false
    if errorlevel 1 (
        echo [LOI] Test do toc do trong SmartParking.%%P.Tests that bai!
        call set FAILED=%%FAILED%% %%P-Performance
    )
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
        if errorlevel 1 (
            echo [LOI] Khong cai duoc reportgenerator, kiem tra mang hoac NuGet roi chay lai.
            exit /b 1
        )
        set REPORTGEN_EXE="%USERPROFILE%\.dotnet\tools\reportgenerator.exe"
    )
)

%REPORTGEN_EXE% -reports:"./TestResults/**/coverage.cobertura.xml" -targetdir:"./CoverageReport" -reporttypes:"Html;TextSummary" -assemblyfilters:"-SmartParking.Shared.Grpc;-*.Infrastructure;-*.Persistence;-SmartParking.Vehicle.API;-Microsoft.*" -classfilters:"-*Migration*;-*DbContextModelSnapshot*;-*Program*;-*DependencyInjection*;-*ExceptionHandlingMiddleware*;-*ErrorExceptionHandler*;-*OpenApiXmlCommentSupport*;-*Flexible*;-*Generated*;-*ApiControllerBase*;-*.Entities.*;-*.DTOs.*;-*Dto*;-*Request*;-*Response*;-*Result*;-*Resources*;-*ErrorMessage*;-*ErrorDetail*;-*Input*;-*Model*;-*Models*;-*BackgroundService*;-*Seeder*;-*Seed*" -filefilters:"-*.generated.cs"
if errorlevel 1 (
    echo [LOI] ReportGenerator khong tao duoc bao cao coverage.
    exit /b 1
)

echo.
echo =====================================================================
echo               KET QUA TONG QUAN CODE COVERAGE
echo =====================================================================
if exist ".\CoverageReport\Summary.txt" (
    type .\CoverageReport\Summary.txt
)
echo =====================================================================
if defined FAILED echo [CANH BAO] Project co test that bai:%FAILED%
echo [HOAN TAT] Chi tiet bao cao HTML duoc luu tai:
echo           %~dp0CoverageReport\index.html
echo =====================================================================
if defined FAILED exit /b 1
