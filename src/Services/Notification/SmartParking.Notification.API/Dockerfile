FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5009
EXPOSE 5109

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Notification/SmartParking.Notification.API/SmartParking.Notification.API.csproj", "src/Services/Notification/SmartParking.Notification.API/"]
COPY ["src/Services/Notification/SmartParking.Notification.Application/SmartParking.Notification.Application.csproj", "src/Services/Notification/SmartParking.Notification.Application/"]
COPY ["src/Services/Notification/SmartParking.Notification.Domain/SmartParking.Notification.Domain.csproj", "src/Services/Notification/SmartParking.Notification.Domain/"]
COPY ["src/Services/Notification/SmartParking.Notification.Persistence/SmartParking.Notification.Persistence.csproj", "src/Services/Notification/SmartParking.Notification.Persistence/"]
COPY ["src/Services/Notification/SmartParking.Notification.Infrastructure/SmartParking.Notification.Infrastructure.csproj", "src/Services/Notification/SmartParking.Notification.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Contracts/SmartParking.Shared.Contracts.csproj", "src/Shared/SmartParking.Shared.Contracts/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Notification/SmartParking.Notification.API/SmartParking.Notification.API.csproj"

COPY . .
WORKDIR "/src/src/Services/Notification/SmartParking.Notification.API"
RUN dotnet build "SmartParking.Notification.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Notification.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Notification.API.dll"]
