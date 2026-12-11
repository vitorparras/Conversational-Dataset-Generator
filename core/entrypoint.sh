#!/bin/sh
# Starts the core of the compose. The core writes beside its executable (the code of the first person, operacao/028), and the
# root filesystem is read-only, so it runs from /app, a tmpfs, with the language service folder mounted inside it. The database
# password is the secret the service names database_password, read here and given to the core alone, in its environment.
set -eu
cp /opt/cdg/Core.Host /opt/cdg/appsettings.json /app/
CDG_Database__Password="$(cat /run/secrets/database_password)"
export CDG_Database__Password
exec /app/Core.Host "$@"
