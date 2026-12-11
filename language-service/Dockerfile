# The language service folder for the compose of the repository root (issue 1111). The core starts the service from the folder
# beside its executable, on the loopback (decisions 0041 and 0043), so this image listens on nothing: its one-shot container
# copies the folder into the volume the core mounts read-only. The folder is assembled with a network, as
# tools/ci/offline-start/build.Dockerfile does; the context is the repository root, .git included, which the origin of
# the folder reads. Bases pinned by tag and digest; git carries no version (#728).
FROM python:3.12-slim-bookworm@sha256:e697c81897302a4c4333bade000d98038fbb21eb064f8ee1fd42d02ebcd9d337 AS build

RUN set -eux; \
    apt-get -o Acquire::Retries=3 update; \
    apt-get -o Acquire::Retries=3 install -y --no-install-recommends git; \
    rm -rf /var/lib/apt/lists/*; \
    useradd --create-home --uid 10001 build

ENV PATH=/home/build/.local/bin:$PATH

USER build

COPY --chown=build:build . /home/build/repo
RUN set -eux; \
    python /home/build/repo/tools/ci/retry.py -- pip install -q --user \
        -r /home/build/repo/tools/ci/service-requirements.txt; \
    python /home/build/repo/tools/build-service/service_folder.py --system linux-x64 --model pt_core_news_md \
        --output /home/build/out

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble@sha256:b1a0b1e8116082810ca5962a25a5fbbbc5c1254562305454f6747122dbf25545

# The packages of the base are upgraded at build (#1224): the fixes of noble-security reach the image before a new
# digest of the base brings them, at the cost of an image that is no longer the same bytes on every build.
RUN set -eux; \
    apt-get -o Acquire::Retries=3 update; \
    apt-get -o Acquire::Retries=3 upgrade -y; \
    rm -rf /var/lib/apt/lists/*

COPY --from=build --chown=app:app /home/build/out/language-service /language-service
RUN install -d -o app -g app /out

USER app

# What an earlier version left in the volume goes first, so the core never sees two folders mixed.
ENTRYPOINT ["sh", "-c", "find /out -mindepth 1 -delete && cp -a /language-service/. /out/"]
