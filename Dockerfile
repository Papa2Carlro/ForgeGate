# Build and runtime for ForgeGate API + CLI (bootstrap/migrate).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ForgeGate.sln ./
COPY src/ForgeGate.Domain/ForgeGate.Domain.csproj src/ForgeGate.Domain/
COPY src/ForgeGate.Application/ForgeGate.Application.csproj src/ForgeGate.Application/
COPY src/ForgeGate.Infrastructure/ForgeGate.Infrastructure.csproj src/ForgeGate.Infrastructure/
COPY src/ForgeGate.Api/ForgeGate.Api.csproj src/ForgeGate.Api/
COPY src/ForgeGate.Cli/ForgeGate.Cli.csproj src/ForgeGate.Cli/
RUN dotnet restore src/ForgeGate.Api/ForgeGate.Api.csproj \
    && dotnet restore src/ForgeGate.Cli/ForgeGate.Cli.csproj
COPY src/ src/
RUN dotnet publish src/ForgeGate.Api/ForgeGate.Api.csproj -c Release -o /app/api --no-restore
RUN dotnet publish src/ForgeGate.Cli/ForgeGate.Cli.csproj -c Release -o /app/cli --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/api ./
COPY src/ForgeGate.Api/appsettings.json ./appsettings.json
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "ForgeGate.Api.dll"]

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS cli
WORKDIR /app
COPY --from=build /app/cli ./
COPY src/ForgeGate.Api/appsettings.json ./appsettings.json
ENTRYPOINT ["dotnet", "ForgeGate.Cli.dll"]