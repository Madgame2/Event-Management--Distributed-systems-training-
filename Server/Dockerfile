FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Server.csproj .
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore --disable-parallel

COPY . .
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

RUN mkdir -p /app/logs && chown -R $APP_UID:$APP_UID /app/logs

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet","Server.dll"]