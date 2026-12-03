FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5001
EXPOSE 5101

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files for caching restore layer
COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Identity/SmartParking.Identity.API/SmartParking.Identity.API.csproj", "src/Services/Identity/SmartParking.Identity.API/"]
COPY ["src/Services/Identity/SmartParking.Identity.Application/SmartParking.Identity.Application.csproj", "src/Services/Identity/SmartParking.Identity.Application/"]
COPY ["src/Services/Identity/SmartParking.Identity.Domain/SmartParking.Identity.Domain.csproj", "src/Services/Identity/SmartParking.Identity.Domain/"]
COPY ["src/Services/Identity/SmartParking.Identity.Persistence/SmartParking.Identity.Persistence.csproj", "src/Services/Identity/SmartParking.Identity.Persistence/"]
COPY ["src/Services/Identity/SmartParking.Identity.Infrastructure/SmartParking.Identity.Infrastructure.csproj", "src/Services/Identity/SmartParking.Identity.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Identity/SmartParking.Identity.API/SmartParking.Identity.API.csproj"

# Copy source code and build
COPY . .
WORKDIR "/src/src/Services/Identity/SmartParking.Identity.API"
RUN dotnet build "SmartParking.Identity.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Identity.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Identity.API.dll"]
