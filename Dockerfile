FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
RUN mkdir -p /var/data && chown $APP_UID:$APP_UID /var/data
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
ENV Data__DatabasePath=/var/data/portfoliohub.db
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["PortfolioHub.csproj", "."]
RUN dotnet restore "PortfolioHub.csproj"
COPY . .
RUN dotnet publish "PortfolioHub.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "PortfolioHub.dll"]
