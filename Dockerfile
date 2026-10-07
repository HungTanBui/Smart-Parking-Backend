# ── Stage 1: Build ──────────────────────────────────────────────
# Build context: smart-parking-backend/ (root của repo này)
# Lưu ý: .dockerignore loại trừ bin/ và obj/ để tránh lỗi NuGet fallback path Windows.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy từng .csproj trước để cache layer restore riêng
COPY SmartParking.Application/SmartParking.Application.csproj  SmartParking.Application/
COPY SmartParking.Domain/SmartParking.Domain.csproj            SmartParking.Domain/
COPY SmartParking.Infrastructure/SmartParking.Infrastructure.csproj SmartParking.Infrastructure/
COPY SmartParking.Persistence/SmartParking.Persistence.csproj  SmartParking.Persistence/
COPY SmartParking.WebAPI/SmartParking.WebAPI.csproj            SmartParking.WebAPI/

# Restore (tạo project.assets.json mới bên trong container, không dùng từ Windows)
RUN dotnet restore SmartParking.WebAPI/SmartParking.WebAPI.csproj

# Copy toàn bộ source (.dockerignore đã loại bin/ obj/)
COPY . .

# Publish – dùng --no-restore vì đã restore ở bước trên trong cùng layer chain
RUN dotnet publish SmartParking.WebAPI/SmartParking.WebAPI.csproj \
    -c Release -o /app/publish --no-restore

# ── Stage 2: Runtime ────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Non-root user (image aspnet:10.0 có sẵn user "app")
USER app

COPY --from=build --chown=app /app/publish .

# Backend dùng InMemory database → không cần connection string thật khi chạy Docker
ENV ASPNETCORE_ENVIRONMENT=Development \
    ASPNETCORE_URLS=http://+:8080

EXPOSE 8080
ENTRYPOINT ["dotnet", "SmartParking.WebAPI.dll"]
