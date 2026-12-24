# The API, the worker and the migrator. Build from the repository root: tools/server.sh build
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props analyzers.globalconfig ./
COPY src/ProteoFM.Modules/*.csproj src/ProteoFM.Modules/packages.lock.json src/ProteoFM.Modules/
COPY src/ProteoFM.Api/*.csproj src/ProteoFM.Api/packages.lock.json src/ProteoFM.Api/
COPY src/ProteoFM.Worker/*.csproj src/ProteoFM.Worker/packages.lock.json src/ProteoFM.Worker/
COPY src/ProteoFM.Migrator/*.csproj src/ProteoFM.Migrator/packages.lock.json src/ProteoFM.Migrator/
RUN for app in Api Worker Migrator; do dotnet restore "src/ProteoFM.$app" --locked-mode || exit 1; done
COPY src src
# One after the other: the projects share the output of ProteoFM.Modules.
RUN for app in Api Worker Migrator; do \
      dotnet publish "src/ProteoFM.$app" --no-restore --configuration Release --output "/out/$app" || exit 1; \
    done

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.24 AS base
# ICU for five languages, tzdata for facility time zones, libldap for directory sign-in,
# openssl to prepare the certificates of directory servers.
RUN apk add --no-cache icu-data-full icu-libs libldap openssl tzdata \
  && mkdir /keys && chown "$APP_UID:$APP_UID" /keys
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
WORKDIR /app
USER $APP_UID

FROM base AS api
COPY --from=build /out/Api ./
ENTRYPOINT ["dotnet", "ProteoFM.Api.dll"]

FROM base AS worker
COPY --from=build /out/Worker ./
ENTRYPOINT ["dotnet", "ProteoFM.Worker.dll"]

FROM base AS migrator
COPY --from=build /out/Migrator ./
ENTRYPOINT ["dotnet", "ProteoFM.Migrator.dll"]
