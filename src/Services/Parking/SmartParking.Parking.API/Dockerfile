FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5002
EXPOSE 5102

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files for caching restore layer
COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Parking/SmartParking.Parking.API/SmartParking.Parking.API.csproj", "src/Services/Parking/SmartParking.Parking.API/"]
COPY ["src/Services/Parking/SmartParking.Parking.Application/SmartParking.Parking.Application.csproj", "src/Services/Parking/SmartParking.Parking.Application/"]
COPY ["src/Services/Parking/SmartParking.Parking.Domain/SmartParking.Parking.Domain.csproj", "src/Services/Parking/SmartParking.Parking.Domain/"]
COPY ["src/Services/Parking/SmartParking.Parking.Persistence/SmartParking.Parking.Persistence.csproj", "src/Services/Parking/SmartParking.Parking.Persistence/"]
COPY ["src/Services/Parking/SmartParking.Parking.Infrastructure/SmartParking.Parking.Infrastructure.csproj", "src/Services/Parking/SmartParking.Parking.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Contracts/SmartParking.Shared.Contracts.csproj", "src/Shared/SmartParking.Shared.Contracts/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Parking/SmartParking.Parking.API/SmartParking.Parking.API.csproj"

# Copy source code and build
COPY . .
WORKDIR "/src/src/Services/Parking/SmartParking.Parking.API"
RUN dotnet build "SmartParking.Parking.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Parking.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Parking.API.dll"]
