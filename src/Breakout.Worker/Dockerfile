# Build context: repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Breakout.sln ./
COPY src/Breakout.Core/Breakout.Core.csproj src/Breakout.Core/
COPY src/Breakout.Infrastructure/Breakout.Infrastructure.csproj src/Breakout.Infrastructure/
COPY src/Breakout.Worker/Breakout.Worker.csproj src/Breakout.Worker/
RUN dotnet restore src/Breakout.Worker/Breakout.Worker.csproj
COPY src/ src/
RUN dotnet publish src/Breakout.Worker/Breakout.Worker.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Breakout.Worker.dll"]
