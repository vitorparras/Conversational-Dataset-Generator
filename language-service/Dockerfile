# The language service folder for the compose of the repository root (issue 1111). The core starts the service from the folder
# beside its executable, on the loopback (decisions 0041 and 0043), so this image listens on nothing: its one-shot container
# copies the folder into the volume the core mounts read-only. The folder is assembled with a network, as
# tools/verify-code/offline_start/build.Dockerfile does; the context is the repository root, .git included, which the origin of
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
    python /home/build/repo/tools/verify-code/retry.py -- pip install -q --user \
        -r /home/build/repo/tools/verify-code/service-requirements.txt; \
    python /home/build/repo/tools/build-service/service_folder.py --system linux-x64 --model pt_core_news_md \
        --output /home/build/out

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble@sha256:62028293921f5bd6db3d9f9119cd29cd926dfd3c2336da23b09f425e40c3c832

COPY --from=build --chown=app:app /home/build/out/language-service /language-service
RUN install -d -o app -g app /out

USER app

# What an earlier version left in the volume goes first, so the core never sees two folders mixed.
ENTRYPOINT ["sh", "-c", "find /out -mindepth 1 -delete && cp -a /language-service/. /out/"]
