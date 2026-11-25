FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5004
EXPOSE 5104

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Session/SmartParking.Session.API/SmartParking.Session.API.csproj", "src/Services/Session/SmartParking.Session.API/"]
COPY ["src/Services/Session/SmartParking.Session.Application/SmartParking.Session.Application.csproj", "src/Services/Session/SmartParking.Session.Application/"]
COPY ["src/Services/Session/SmartParking.Session.Domain/SmartParking.Session.Domain.csproj", "src/Services/Session/SmartParking.Session.Domain/"]
COPY ["src/Services/Session/SmartParking.Session.Persistence/SmartParking.Session.Persistence.csproj", "src/Services/Session/SmartParking.Session.Persistence/"]
COPY ["src/Services/Session/SmartParking.Session.Infrastructure/SmartParking.Session.Infrastructure.csproj", "src/Services/Session/SmartParking.Session.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Contracts/SmartParking.Shared.Contracts.csproj", "src/Shared/SmartParking.Shared.Contracts/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Pricing/SmartParking.Shared.Pricing.csproj", "src/Shared/SmartParking.Shared.Pricing/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Session/SmartParking.Session.API/SmartParking.Session.API.csproj"

COPY . .
WORKDIR "/src/src/Services/Session/SmartParking.Session.API"
RUN dotnet build "SmartParking.Session.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Session.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
RUN mkdir -p /app/storage/session-images && chown -R app:app /app/storage
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Session.API.dll"]
