# Build context: repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Breakout.sln ./
COPY src/Breakout.Core/Breakout.Core.csproj src/Breakout.Core/
COPY src/Breakout.Infrastructure/Breakout.Infrastructure.csproj src/Breakout.Infrastructure/
COPY src/Breakout.Api/Breakout.Api.csproj src/Breakout.Api/
RUN dotnet restore src/Breakout.Api/Breakout.Api.csproj
COPY src/ src/
RUN dotnet publish src/Breakout.Api/Breakout.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
COPY data/oslo-universe.csv data/oslo-universe.csv
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Breakout.Api.dll"]
