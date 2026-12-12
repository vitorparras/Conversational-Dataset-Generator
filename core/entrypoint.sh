#!/bin/sh
# Starts the core of the compose. The core writes beside its executable (the code of the first person, operacao/028), and the
# root filesystem is read-only, so it runs from /app, a tmpfs, with the language service folder mounted inside it. The database
# password is the secret the service names database_password: the core reads it from its file, so it never enters the environment.
set -eu
cp /opt/cdg/Core.Host /opt/cdg/appsettings.json /app/
export CDG_Database__PasswordFile=/run/secrets/database_password
exec /app/Core.Host "$@"
