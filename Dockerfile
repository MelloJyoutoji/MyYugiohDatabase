FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

COPY . .

RUN dotnet restore MyCardBase.Server/MyCardBase.Server.csproj

RUN dotnet publish MyCardBase.Server/MyCardBase.Server.csproj \
    --configuration Release \
    --output /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0

WORKDIR /app

COPY --from=build /app/publish .

ENTRYPOINT ["sh", "-c", "dotnet MyCardBase.Server.dll --urls http://0.0.0.0:${PORT}"]