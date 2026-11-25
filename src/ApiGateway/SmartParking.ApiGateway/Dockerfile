FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files for caching restore layer
COPY ["Directory.Packages.props", "./"]
COPY ["src/ApiGateway/SmartParking.ApiGateway/SmartParking.ApiGateway.csproj", "src/ApiGateway/SmartParking.ApiGateway/"]
COPY ["src/Shared/SmartParking.Shared.Contracts/SmartParking.Shared.Contracts.csproj", "src/Shared/SmartParking.Shared.Contracts/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]
RUN dotnet restore "src/ApiGateway/SmartParking.ApiGateway/SmartParking.ApiGateway.csproj"

# Copy source code and build
COPY . .
WORKDIR "/src/src/ApiGateway/SmartParking.ApiGateway"
RUN dotnet build "SmartParking.ApiGateway.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.ApiGateway.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.ApiGateway.dll"]
