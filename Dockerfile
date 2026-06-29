# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore first (cached unless a project file changes). Copy every csproj the API
# references so the restore graph resolves.
COPY ["src/CartService/Cart.Api/Cart.Api.csproj", "src/CartService/Cart.Api/"]
COPY ["src/CartService/Cart.Infrastructure/Cart.Infrastructure.csproj", "src/CartService/Cart.Infrastructure/"]
COPY ["src/CartService/Cart.Domain/Cart.Domain.csproj", "src/CartService/Cart.Domain/"]
RUN dotnet restore "src/CartService/Cart.Api/Cart.Api.csproj"

COPY . .
RUN dotnet publish "src/CartService/Cart.Api/Cart.Api.csproj" \
    -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
# Run as the image's predefined non-root user.
USER $APP_UID
ENTRYPOINT ["dotnet", "Cart.Api.dll"]
