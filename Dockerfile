# Builds and runs the server. Game data comes from your own Diablo III folder, mounted at /game
# (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
RUN apt-get update && apt-get install -y --no-install-recommends build-essential cmake && rm -rf /var/lib/apt/lists/*
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/DiIiS-NA/Blizzless.csproj src/DiIiS-NA/
COPY src/DiIiSNet/BZNET.csproj src/DiIiSNet/
RUN dotnet restore src/DiIiS-NA/Blizzless.csproj -r linux-x64
COPY . .
RUN dotnet publish src/DiIiS-NA/Blizzless.csproj -c Release -r linux-x64 --self-contained false --no-restore -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
ENV DIIIS_STORAGE_GAMEDATAPATH=/game \
    DIIIS_BATTLESERVER_BINDIP=0.0.0.0 \
    DIIIS_GAMESERVER_BINDIP=0.0.0.0 \
    DIIIS_REST_IP=0.0.0.0 \
    DIIIS_DB_HOST=db
EXPOSE 1119 1345 8083 9800
ENTRYPOINT ["./Blizzless"]
