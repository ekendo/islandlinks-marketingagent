FROM node:24.24.0-bookworm-slim@sha256:57701ab7c5e907b8a28c043c4ae5dad66156fc2016bc05602f07d688cf2c0202 AS web-build
WORKDIR /web
COPY apps/web/package.json apps/web/package-lock.json ./
RUN npm ci --no-fund --no-audit
COPY apps/web/ ./
ENV NG_BUILD_MAX_WORKERS=2
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS api-build
WORKDIR /source
COPY global.json ./
COPY contracts/ contracts/
COPY src/ src/
COPY scripts/build-json-dependencies.sh scripts/
COPY licenses/ licenses/
RUN ./scripts/build-json-dependencies.sh
RUN dotnet restore src/MarketingAgent.Api --locked-mode
RUN dotnet publish src/MarketingAgent.Api -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS api
RUN apt-get update \
    && apt-get upgrade -y --no-install-recommends \
    && apt-get install -y --no-install-recommends sqlite3 curl \
    && rm -rf /var/lib/apt/lists/* /var/log/apt/* /var/log/dpkg.log \
    && install -d -o app -g app -m 0700 /data \
    && install -o app -g app -m 0600 /dev/null /data/.volume
WORKDIR /app
COPY --from=api-build /publish/ ./
COPY deploy/database-admin.sh ./
COPY licenses/ /app/licenses/
COPY LICENSE NOTICE /app/licenses/
COPY --from=api-build /source/.generated/json-everything/SHA256SUMS /app/licenses/json-source-assemblies.sha256
ENV DatabasePath=/data/marketingagent.sqlite
USER app
ENTRYPOINT ["dotnet", "MarketingAgent.Api.dll"]

FROM nginx:stable-alpine@sha256:83cc137be6094da4a311e2882a048eb15d463ff06250f4c05dd611d27468bdce AS web
RUN apk upgrade --no-cache
COPY deploy/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=web-build /web/dist/browser/ /usr/share/nginx/html/
COPY --from=web-build /web/dist/3rdpartylicenses.txt /usr/share/nginx/html/third-party-licenses.txt
COPY LICENSE NOTICE /usr/share/nginx/html/
