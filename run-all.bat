@echo off
echo =======================================================
echo   Smart Parking System - Starting All Services
echo =======================================================

docker start smartparking-redis >nul 2>&1

start "1. Identity API (Port 5001)" cmd /k "dotnet run --project src\Services\Identity\SmartParking.Identity.API\SmartParking.Identity.API.csproj"
start "2. Parking API (Port 5002)" cmd /k "dotnet run --project src\Services\Parking\SmartParking.Parking.API\SmartParking.Parking.API.csproj"
start "3. Vehicle API (Port 5003)" cmd /k "dotnet run --project src\Services\Vehicle\SmartParking.Vehicle.API\SmartParking.Vehicle.API.csproj"
start "4. Session API (Port 5004)" cmd /k "dotnet run --project src\Services\Session\SmartParking.Session.API\SmartParking.Session.API.csproj"
start "5. Payment API (Port 5007)" cmd /k "dotnet run --project src\Services\Payment\SmartParking.Payment.API\SmartParking.Payment.API.csproj"
start "6. Notification API (Port 5009)" cmd /k "dotnet run --project src\Services\Notification\SmartParking.Notification.API\SmartParking.Notification.API.csproj"
start "7. API Gateway (Port 8080)" cmd /k "dotnet run --project src\ApiGateway\SmartParking.ApiGateway\SmartParking.ApiGateway.csproj"

echo.
echo All microservices have been launched in separate windows!
echo Swagger UI will automatically pop up in your browser for:
echo   - Identity API: http://localhost:5001/swagger
echo   - Parking API:  http://localhost:5002/swagger
echo   - Vehicle API:  http://localhost:5003/swagger
echo   - Session API:  http://localhost:5004/swagger
echo   - Payment API:  http://localhost:5007/swagger
echo   - Notification API: http://localhost:5009/swagger
echo   - API Gateway:  http://localhost:8080
echo =======================================================
