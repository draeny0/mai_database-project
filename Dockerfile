FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Bank.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release --no-restore -o /out
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_HTTP_PORTS=8080 TZ=Europe/Moscow
USER $APP_UID
ENTRYPOINT ["dotnet","Bank.dll"]
