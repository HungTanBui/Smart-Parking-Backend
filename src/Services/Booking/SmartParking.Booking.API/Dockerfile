FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5008
EXPOSE 5108

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "./"]
COPY ["src/Services/Booking/SmartParking.Booking.API/SmartParking.Booking.API.csproj", "src/Services/Booking/SmartParking.Booking.API/"]
COPY ["src/Services/Booking/SmartParking.Booking.Application/SmartParking.Booking.Application.csproj", "src/Services/Booking/SmartParking.Booking.Application/"]
COPY ["src/Services/Booking/SmartParking.Booking.Domain/SmartParking.Booking.Domain.csproj", "src/Services/Booking/SmartParking.Booking.Domain/"]
COPY ["src/Services/Booking/SmartParking.Booking.Persistence/SmartParking.Booking.Persistence.csproj", "src/Services/Booking/SmartParking.Booking.Persistence/"]
COPY ["src/Services/Booking/SmartParking.Booking.Infrastructure/SmartParking.Booking.Infrastructure.csproj", "src/Services/Booking/SmartParking.Booking.Infrastructure/"]
COPY ["src/Shared/SmartParking.Shared.Contracts/SmartParking.Shared.Contracts.csproj", "src/Shared/SmartParking.Shared.Contracts/"]
COPY ["src/Shared/SmartParking.Shared.Grpc/SmartParking.Shared.Grpc.csproj", "src/Shared/SmartParking.Shared.Grpc/"]
COPY ["src/Shared/SmartParking.Shared.Pricing/SmartParking.Shared.Pricing.csproj", "src/Shared/SmartParking.Shared.Pricing/"]
COPY ["src/Shared/SmartParking.Shared.Infrastructure/SmartParking.Shared.Infrastructure.csproj", "src/Shared/SmartParking.Shared.Infrastructure/"]

RUN dotnet restore "src/Services/Booking/SmartParking.Booking.API/SmartParking.Booking.API.csproj"

COPY . .
WORKDIR "/src/src/Services/Booking/SmartParking.Booking.API"
RUN dotnet build "SmartParking.Booking.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SmartParking.Booking.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
ENTRYPOINT ["dotnet", "SmartParking.Booking.API.dll"]
