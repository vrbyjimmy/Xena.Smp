# The server with the web application of the administration, in one image. Build it in this folder:
#   docker build -t xena-smp .

FROM --platform=$BUILDPLATFORM node:24-slim AS web
WORKDIR /web-src
COPY src/Xena.Smp.Server/ClientApp/package.json src/Xena.Smp.Server/ClientApp/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/Xena.Smp.Server/ClientApp/ ./
RUN npm run build -- --outDir /web --emptyOutDir

# the result has no code of one platform, so it is built on that of the builder
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS server
WORKDIR /repo
COPY Directory.Build.props Directory.Packages.props README.md NOTICE LICENSE LICENSE-MPL-2.0 ./
COPY src/Xena.Smp.Core/ src/Xena.Smp.Core/
COPY src/Xena.Smp.Data/ src/Xena.Smp.Data/
COPY src/Xena.Smp.Server/ src/Xena.Smp.Server/
# shown beside the version
ARG BUILD_NUMBER=
RUN dotnet publish src/Xena.Smp.Server --configuration Release --output /app -p:UseAppHost=false -p:SkipWebApplication=true -p:BuildNumber=$BUILD_NUMBER
COPY LICENSE LICENSE-MPL-2.0 NOTICE /app/
RUN mkdir /logs

FROM mcr.microsoft.com/dotnet/aspnet:11.0
LABEL org.opencontainers.image.title="Xena.Smp" \
      org.opencontainers.image.description="Service Metadata Publisher (SMP) for Peppol and OASIS BDXR networks, a .NET port of phoss-SMP" \
      org.opencontainers.image.source="https://github.com/vrbyjimmy/Xena.Smp" \
      org.opencontainers.image.licenses="Apache-2.0 AND MPL-2.0"
WORKDIR /app
COPY --from=server /app ./
COPY --from=web /web ./wwwroot/admin
# the log in files (Logging:File) is all that is written here; everything else is in the database
COPY --from=server --chown=$APP_UID /logs ./logs
USER $APP_UID
# HTTP for a reverse proxy where HTTPS ends; with Kestrel__Endpoints__Https__* the server does HTTPS itself (see the README)
EXPOSE 8080 8443
ENTRYPOINT ["dotnet", "Xena.Smp.Server.dll"]
