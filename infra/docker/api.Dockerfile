# Build from the repository root:  docker build -f infra/docker/api.Dockerfile .
# The SDK stage runs on the build machine's own architecture; the published output is portable.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src ./src
# The build also verifies configuration for every required environment.
RUN dotnet publish src/Marketplace.Api/Marketplace.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
# Also runs the one-off commands: migrate, seed, grant-platform-role.
ENTRYPOINT ["dotnet", "Marketplace.Api.dll"]
