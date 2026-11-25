FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5010
EXPOSE 5110


FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Workforce/SmartParking.Workforce.API/SmartParking.Workforce.API.csproj", "src/Services/Workforce/SmartParking.Workforce.API/"]
COPY ["src/Services/Workforce/SmartParking.Workforce.Application/SmartParking.Workforce.Application.csproj", "src/Services/Workforce/SmartParking.Workforce.Application/"]
COPY ["src/Services/Workforce/SmartParking.Workforce.Domain/SmartParking.Workforce.Domain.csproj", "src/Services/Workforce/SmartParking.Workforce.Domain/"]
COPY ["src/Services/Workforce/SmartParking.Workforce.Persistence/SmartParking.Workforce.Persistence.csproj", "src/Services/Workforce/SmartParking.Workforce.Persistence/"]
COPY ["src/Services/Workforce/SmartParking.Workforce.Infrastructure/SmartParking.Workforce.Infrastructure.csproj", "src/Services/Workforce/SmartParking.Workforce.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Contracts/SmartParking.Shared.Contracts.csproj", "src/Shared/SmartParking.Shared.Contracts/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Workforce/SmartParking.Workforce.API/SmartParking.Workforce.API.csproj"

COPY . .
WORKDIR "/src/src/Services/Workforce/SmartParking.Workforce.API"
RUN dotnet build "SmartParking.Workforce.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Workforce.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Workforce.API.dll"]
