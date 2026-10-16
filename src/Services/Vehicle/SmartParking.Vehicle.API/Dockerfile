FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5003
EXPOSE 5103

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Vehicle/SmartParking.Vehicle.API/SmartParking.Vehicle.API.csproj", "src/Services/Vehicle/SmartParking.Vehicle.API/"]
COPY ["src/Services/Vehicle/SmartParking.Vehicle.Application/SmartParking.Vehicle.Application.csproj", "src/Services/Vehicle/SmartParking.Vehicle.Application/"]
COPY ["src/Services/Vehicle/SmartParking.Vehicle.Domain/SmartParking.Vehicle.Domain.csproj", "src/Services/Vehicle/SmartParking.Vehicle.Domain/"]
COPY ["src/Services/Vehicle/SmartParking.Vehicle.Persistence/SmartParking.Vehicle.Persistence.csproj", "src/Services/Vehicle/SmartParking.Vehicle.Persistence/"]
COPY ["src/Services/Vehicle/SmartParking.Vehicle.Infrastructure/SmartParking.Vehicle.Infrastructure.csproj", "src/Services/Vehicle/SmartParking.Vehicle.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Vehicle/SmartParking.Vehicle.API/SmartParking.Vehicle.API.csproj"

COPY . .
WORKDIR "/src/src/Services/Vehicle/SmartParking.Vehicle.API"
RUN dotnet build "SmartParking.Vehicle.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Vehicle.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Vehicle.API.dll"]
