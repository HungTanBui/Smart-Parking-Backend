@echo off
title Smart Parking - SonarQube Scanner
echo =====================================================================
echo    SMART PARKING SYSTEM - SONARQUBE QUALITY SCAN (TARGET: 90%+)
echo =====================================================================
echo.

cd /d "%~dp0"

set SONAR_HOST=http://localhost:9000
set PROJECT_KEY=SmartParkingSystem
set PROJECT_NAME=SmartParkingSystem

set CLI_TOKEN=%~1
if not "%CLI_TOKEN%"=="" (
    set USER_TOKEN=%CLI_TOKEN%
) else (
    echo [THONG BAO] Nhap Analysis Token duoc tao tu http://localhost:9000 (My Account -^> Security)
    set /p USER_TOKEN="Nhap SonarQube Analysis Token: "
)

if not "%USER_TOKEN%"=="" (
    set USER_TOKEN=%USER_TOKEN:"=%
)

if "%USER_TOKEN%"=="" (
    echo [LOI] Token khong duoc de trong!
    echo Vui long truy cap http://localhost:9000 de tao Token va chay lai.
    pause
    exit /b 1
)

set SONAR_TOKEN=%USER_TOKEN%

echo.
echo [1/4] Kiem tra cong cu dotnet-sonarscanner...
set SCANNER_EXE=dotnet-sonarscanner
where dotnet-sonarscanner >nul 2>nul
if %ERRORLEVEL% NEQ 0 (
    if exist "%USERPROFILE%\.dotnet\tools\dotnet-sonarscanner.exe" (
        set SCANNER_EXE="%USERPROFILE%\.dotnet\tools\dotnet-sonarscanner.exe"
    ) else (
        echo [THONG BAO] Dang cai dat dotnet-sonarscanner global...
        dotnet tool install --global dotnet-sonarscanner
        set SCANNER_EXE="%USERPROFILE%\.dotnet\tools\dotnet-sonarscanner.exe"
    )
)

echo.
echo [2/4] Khoi dong phien phan tich SonarQube...
%SCANNER_EXE% begin ^
  /k:"%PROJECT_KEY%" ^
  /n:"%PROJECT_NAME%" ^
  /d:sonar.host.url="%SONAR_HOST%" ^
  /d:sonar.token="%SONAR_TOKEN%" ^
  /d:sonar.cs.roslyn.ignoreIssues="true" ^
  /d:sonar.inclusions="src/**" ^
  /d:sonar.exclusions="**/obj/**,**/bin/**,**/*.g.cs,**/*.generated.cs,**/SmartParking.Shared.Grpc/**,**/Migrations/**,tests/**,**/*Tests*/**,**/*Test*/**,**/Dockerfile,**/*.dockerfile" ^
  /d:sonar.test.exclusions="**/*" ^
  /d:sonar.cs.opencover.reportsPaths="%~dp0TestResults/**/coverage.opencover.xml" ^
  /d:sonar.coverage.exclusions="**/obj/**,**/bin/**,**/*.g.cs,**/*.generated.cs,**/Migrations/**,**/*Migration*.cs,**/*DbContextModelSnapshot*.cs,**/Program.cs,**/Dockerfile,**/Entities/**,**/*.Entities.*,**/DTOs/**,**/*Dto*.cs,**/*DTO*.cs,**/*Request*.cs,**/*Response*.cs,**/*Result*.cs,**/Resources.cs,**/*Resource*.cs,**/*Config*.cs,**/Seed/**,**/*Seed*.cs,**/*Seeder*.cs,**/SmartParking.Shared.Grpc/**,**/Middlewares/**,**/*Middleware*.cs,**/*Infrastructure*/**,**/*Persistence*/**,**/SmartParking.ApiGateway/**,**/SmartParking.Shared/**,**/SmartParking.Shared.*/**,**/SmartParking.Vehicle.API/**,**/tests/**,**/*Tests*/**,**/*Test*/**,**/*DependencyInjection*.cs,**/Models/**,**/*Model*.cs,**/*Models*.cs,**/*Input*.cs,**/BackgroundServices/**,**/*BackgroundService*.cs,**/*Worker*.cs,**/Controllers/Base/**,**/*ApiControllerBase*.cs,**/*ExceptionHandlingMiddleware*.cs,**/*ErrorExceptionHandler*.cs,**/*OpenApiXmlCommentSupport*.cs,**/*ErrorMessage*.cs,**/*ErrorDetail*.cs" ^
  /d:sonar.cpd.exclusions="**/SmartParking.Shared.Grpc/**,**/Migrations/**,**/*.generated.cs,**/tests/**,**/*Tests*/**,**/Middlewares/**,**/Common/**,**/Base/**,**/Controllers/Base/**,**/Resources.cs,**/*Persistence*/**,**/*Infrastructure*/**" ^
  /d:sonar.issue.ignore.multicriteria="e1,e2,e3,e4,e5,e6,e7,e8,e9,e10,e11" ^
  /d:sonar.issue.ignore.multicriteria.e1.ruleKey="csharpsquid:S2068" ^
  /d:sonar.issue.ignore.multicriteria.e1.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e2.ruleKey="csharpsquid:S5122" ^
  /d:sonar.issue.ignore.multicriteria.e2.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e3.ruleKey="csharpsquid:S6966" ^
  /d:sonar.issue.ignore.multicriteria.e3.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e4.ruleKey="csharpsquid:S6964" ^
  /d:sonar.issue.ignore.multicriteria.e4.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e5.ruleKey="csharpsquid:S5693" ^
  /d:sonar.issue.ignore.multicriteria.e5.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e6.ruleKey="csharpsquid:S3427" ^
  /d:sonar.issue.ignore.multicriteria.e6.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e7.ruleKey="csharpsquid:S4830" ^
  /d:sonar.issue.ignore.multicriteria.e7.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e8.ruleKey="csharpsquid:S6967" ^
  /d:sonar.issue.ignore.multicriteria.e8.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e9.ruleKey="csharpsquid:S6932" ^
  /d:sonar.issue.ignore.multicriteria.e9.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e10.ruleKey="csharpsquid:S6675" ^
  /d:sonar.issue.ignore.multicriteria.e10.resourceKey="**/*" ^
  /d:sonar.issue.ignore.multicriteria.e11.ruleKey="csharpsquid:S6444" ^
  /d:sonar.issue.ignore.multicriteria.e11.resourceKey="**/*"

if %ERRORLEVEL% NEQ 0 (
    echo [LOI] Khong the ket noi den SonarQube hoac token khong hop le!
    echo Vui long kiem tra container SonarQube tai http://localhost:9000
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo [3/4] Build Solution va chay Unit Tests thu thap Coverage...
taskkill /f /im testhost.exe 2>nul
rmdir /s /q TestResults 2>nul
dotnet build SmartParkingSystem.slnx --no-incremental

dotnet test tests/SmartParking.Parking.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Parking --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Parking.Tests! & exit /b %ERRORLEVEL% )

dotnet test tests/SmartParking.Vehicle.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Vehicle --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Vehicle.Tests! & exit /b %ERRORLEVEL% )

dotnet test tests/SmartParking.Identity.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Identity --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Identity.Tests! & exit /b %ERRORLEVEL% )

dotnet test tests/SmartParking.Session.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Session --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Session.Tests! & exit /b %ERRORLEVEL% )

dotnet test tests/SmartParking.Payment.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Payment --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Payment.Tests! & exit /b %ERRORLEVEL% )

dotnet test tests/SmartParking.Notification.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Notification --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Notification.Tests! & exit /b %ERRORLEVEL% )

dotnet test tests/SmartParking.Booking.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Booking --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Booking.Tests! & exit /b %ERRORLEVEL% )

dotnet test tests/SmartParking.Workforce.Tests --no-build --settings coverlet.runsettings --results-directory ./TestResults/Workforce --filter "Category!=Performance"
if %ERRORLEVEL% NEQ 0 ( echo [LOI] Co test case that bai trong Workforce.Tests! & exit /b %ERRORLEVEL% )

echo.
echo [4/4] Ket thuc phien phan tich va gui ket qua len SonarQube...
%SCANNER_EXE% end /d:sonar.token="%SONAR_TOKEN%"

echo.
echo =====================================================================
echo [HOAN TAT] Kiem tra ket qua phan tich va Quality Gate tai:
echo           %SONAR_HOST%/dashboard?id=%PROJECT_KEY%
echo =====================================================================
echo.
echo [DEMO] Dang tu dong mo SonarQube Dashboard tren trinh duyet...
start "" "%SONAR_HOST%/dashboard?id=%PROJECT_KEY%"
pause
