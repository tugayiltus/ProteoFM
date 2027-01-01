# The API, the worker, the migrator and the image service. Build from the repository root: tools/server.sh build
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props analyzers.globalconfig ./
COPY src/ProteoFM.Modules/*.csproj src/ProteoFM.Modules/packages.lock.json src/ProteoFM.Modules/
COPY src/ProteoFM.Api/*.csproj src/ProteoFM.Api/packages.lock.json src/ProteoFM.Api/
COPY src/ProteoFM.Worker/*.csproj src/ProteoFM.Worker/packages.lock.json src/ProteoFM.Worker/
COPY src/ProteoFM.Images/*.csproj src/ProteoFM.Images/packages.lock.json src/ProteoFM.Images/
COPY src/ProteoFM.Migrator/*.csproj src/ProteoFM.Migrator/packages.lock.json src/ProteoFM.Migrator/
RUN for app in Api Worker Migrator Images; do dotnet restore "src/ProteoFM.$app" --locked-mode || exit 1; done
COPY src src
# One after the other: the projects share the output of ProteoFM.Modules.
# Packages bring their native files for every system. Those for Windows, macOS and Android add about 350 MB to
# each program and never run in these images, so they go in the same step, with the copies in the folders of the build.
RUN for app in Api Worker Migrator Images; do \
      dotnet publish "src/ProteoFM.$app" --no-restore --configuration Release --output "/out/$app" || exit 1; \
      rm -rf "/out/$app/runtimes/"win* "/out/$app/runtimes/"osx* "/out/$app/runtimes/"linux-bionic*; \
    done \
  && rm -rf src/*/bin src/*/obj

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

# Apart from the others: it needs none of their tools and has no place for keys. Without a diagnostic port the runtime
# writes no file, so the file system can stay closed.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.24 AS images
ENV DOTNET_EnableDiagnostics=0
WORKDIR /app
USER $APP_UID
COPY --from=build /out/Images ./
ENTRYPOINT ["dotnet", "ProteoFM.Images.dll"]
