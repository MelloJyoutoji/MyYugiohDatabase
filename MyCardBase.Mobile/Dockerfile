FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

COPY MyCardBase.Contracts/MyCardBase.Contracts.csproj MyCardBase.Contracts/
COPY MyCardBase.Mobile/MyCardBase.Mobile.csproj MyCardBase.Mobile/

RUN dotnet restore MyCardBase.Mobile/MyCardBase.Mobile.csproj

COPY MyCardBase.Contracts/ MyCardBase.Contracts/
COPY MyCardBase.Mobile/ MyCardBase.Mobile/

RUN dotnet publish MyCardBase.Mobile/MyCardBase.Mobile.csproj \
    --configuration Release \
    --output /app/publish \
    --no-restore

FROM nginx:1.27-alpine

ENV PORT=10000 \
    NGINX_ENVSUBST_FILTER=PORT

COPY MyCardBase.Mobile/nginx.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html

EXPOSE 10000
