FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5007
EXPOSE 5107

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Payment/SmartParking.Payment.API/SmartParking.Payment.API.csproj", "src/Services/Payment/SmartParking.Payment.API/"]
COPY ["src/Services/Payment/SmartParking.Payment.Application/SmartParking.Payment.Application.csproj", "src/Services/Payment/SmartParking.Payment.Application/"]
COPY ["src/Services/Payment/SmartParking.Payment.Domain/SmartParking.Payment.Domain.csproj", "src/Services/Payment/SmartParking.Payment.Domain/"]
COPY ["src/Services/Payment/SmartParking.Payment.Persistence/SmartParking.Payment.Persistence.csproj", "src/Services/Payment/SmartParking.Payment.Persistence/"]
COPY ["src/Services/Payment/SmartParking.Payment.Infrastructure/SmartParking.Payment.Infrastructure.csproj", "src/Services/Payment/SmartParking.Payment.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Contracts/SmartParking.Shared.Contracts.csproj", "src/Shared/SmartParking.Shared.Contracts/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Payment/SmartParking.Payment.API/SmartParking.Payment.API.csproj"

COPY . .
WORKDIR "/src/src/Services/Payment/SmartParking.Payment.API"
RUN dotnet build "SmartParking.Payment.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Payment.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Payment.API.dll"]

