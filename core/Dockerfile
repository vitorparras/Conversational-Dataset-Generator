# The core for the compose of the repository root (issue 1111): published for linux-x64 as one executable, beside its settings
# file, as tools/ci/package.py publishes it. Bases pinned by tag and digest; the SDK is the one of global.json and
# the runtime the one of the offline start. The .git goes in because the build reads the commit from it, and the .editorconfig
# because it sets the analyzer rules the build treats as errors.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build

WORKDIR /src
COPY global.json .editorconfig ./
COPY .git .git
COPY core core
RUN set -eux; \
    dotnet restore core/src/Core.Host/Core.Host.csproj --locked-mode -p:RuntimeIdentifier=linux-x64; \
    dotnet publish core/src/Core.Host/Core.Host.csproj --no-restore --configuration Release -p:ContinuousIntegrationBuild=true \
        --runtime linux-x64 --output /out

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble@sha256:b1a0b1e8116082810ca5962a25a5fbbbc5c1254562305454f6747122dbf25545

# The packages of the base are upgraded at build (#1224): the fixes of noble-security reach the image before a new
# digest of the base brings them, at the cost of an image that is no longer the same bytes on every build.
RUN set -eux; \
    apt-get -o Acquire::Retries=3 update; \
    apt-get -o Acquire::Retries=3 upgrade -y; \
    rm -rf /var/lib/apt/lists/*

COPY --from=build /out/ /opt/cdg/
COPY --chmod=755 core/entrypoint.sh /usr/local/bin/cdg-core

# The executable extracts its native libraries at start; the root filesystem is read-only, and /tmp is where it may write.
ENV DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp

USER app

ENTRYPOINT ["/usr/local/bin/cdg-core"]
