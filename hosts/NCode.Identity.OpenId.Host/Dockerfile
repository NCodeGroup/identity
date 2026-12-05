# syntax=docker/dockerfile:1
#
# The production image of NCode.Identity.OpenId.Host (ADR-1248). Build it from the repository root; it takes no build
# argument:
#
#   docker buildx build --platform linux/amd64,linux/arm64 \
#     --file hosts/NCode.Identity.OpenId.Host/Dockerfile .
#
# Every base image is pinned by tag and by the digest of its multi-architecture index, and Dependabot moves the digests
# (ADR-1248). The Node major equals the single pin in .node-version at the repository root, which the Definition of Done
# checks (ADR-1152). Dockerfile.test.ps1 beside this file checks each built image's contract, which project-template's
# Container image check runs (ADR-1248).
#
# Every build stage runs on the build machine's own architecture and cross-publishes for the target, so a multi-arch
# build needs no emulation: the only target-architecture stage copies files and runs nothing.

# The interactive login and consent bundle (apps/auth) and the setup wizard bundle (apps/setup). Their output is static
# files, identical on every architecture.
FROM --platform=$BUILDPLATFORM node:26-trixie-slim@sha256:0266f6c9d930c7e62881a56f737231ea23fc02b0e96703da0784a09032f71389 AS frontend
WORKDIR /source/frontend
COPY frontend/ ./
# pnpm is installed at the exact version package.json's packageManager field pins.
RUN npm install --global --no-fund --no-audit "$(node --print "require('./package.json').packageManager")"
RUN --mount=type=cache,id=pnpm-store,target=/root/.local/share/pnpm/store \
    pnpm install --frozen-lockfile
RUN pnpm exec turbo run build --filter=@ncodegroup/identity-app-auth --filter=@ncodegroup/identity-app-setup

# The host and its migration worker, published framework-dependent for the target architecture. The worker ships in
# the host's image so the schema a release migrates to is always the schema that release's host reads (ADR-1180).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build
ARG TARGETARCH
# The build context carries no .git directory, so the version comes from version.json alone, which a release's tagged
# commit sets to the release's version (ADR-1505).
ENV NBGV_GitEngine=Disabled
WORKDIR /source
COPY . .
# A multi-arch build runs this stage once per target at the same time. The NuGet cache is locked, not shared, because
# NuGet extracts a package through a temporary file that a concurrent restore of the same package cannot see.
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet publish hosts/NCode.Identity.OpenId.Host/NCode.Identity.OpenId.Host.csproj \
        --configuration Release \
        --arch "$TARGETARCH" \
        --no-self-contained \
        --output /app/publish \
        -p:UseAppHost=false \
        -p:GeneratePackageOnBuild=false \
    && dotnet publish hosts/NCode.Identity.OpenId.Host.MigrationService/NCode.Identity.OpenId.Host.MigrationService.csproj \
        --configuration Release \
        --arch "$TARGETARCH" \
        --no-self-contained \
        --output /app/migrations \
        -p:UseAppHost=false \
        -p:GeneratePackageOnBuild=false

# Visual Studio's container fast mode debugs against this stage (DockerfileFastModeStage defaults to "base"), which
# needs a shell; the production image below is built FROM the chiseled variant instead.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble@sha256:446dbac5f41166b69462c29c109999b5bfc893993c4fe112cfe4a25e953272c5 AS base
WORKDIR /app
USER $APP_UID
EXPOSE 8080

# The production image: a chiseled (distroless) runtime with no shell or package manager, running as the non-root
# 'app' user by numeric id so Kubernetes can enforce runAsNonRoot. The "extra" variant carries ICU and time zone data.
# The image serves HTTPS only on 8443 (ASPNETCORE_URLS takes precedence over the base image's ASPNETCORE_HTTP_PORTS)
# from the PEM certificate and key mounted at /etc/ncode-identity/tls; the host refuses to start without a usable
# certificate unless LocalDevelopment:Enabled is set (ADR-1504).
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra@sha256:34effe1dcde0312696c4d45bcb8782f8b3f8dbc7b05510e4c80b3d7ba23252b6 AS final
# The image's name and license; the workflow that publishes the image adds its source, version and revision.
LABEL org.opencontainers.image.title="ncode-identity-host" \
      org.opencontainers.image.licenses="Apache-2.0"
WORKDIR /app
COPY --from=build /app/publish ./
# Run with the working directory /app/migrations and 'dotnet NCode.Identity.OpenId.Host.MigrationService.dll'.
COPY --from=build /app/migrations ./migrations/
COPY --from=frontend /source/frontend/apps/auth/dist ./auth/
ENV InteractiveAuthentication__BundleRootPath=/app/auth
COPY --from=frontend /source/frontend/apps/setup/dist ./setup/
ENV Setup__BundleRootPath=/app/setup
# The console writes one JSON object per line with a UTC timestamp, so a container log collector keeps an entry and its
# exception in one record (ADR-1248).
ENV Logging__Console__FormatterName=json \
    Logging__Console__FormatterOptions__UseUtcTimestamp=true \
    Logging__Console__FormatterOptions__TimestampFormat=O
ENV ASPNETCORE_URLS=https://+:8443 \
    Kestrel__Certificates__Default__Path=/etc/ncode-identity/tls/tls.crt \
    Kestrel__Certificates__Default__KeyPath=/etc/ncode-identity/tls/tls.key
USER $APP_UID
EXPOSE 8443
ENTRYPOINT ["dotnet", "NCode.Identity.OpenId.Host.dll"]
