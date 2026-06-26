# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore first (cached unless the project file changes).
COPY ["src/CartService/Cart.Api/Cart.Api.csproj", "src/CartService/Cart.Api/"]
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
