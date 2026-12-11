#!/usr/bin/env sh
# The three passwords of the database for the compose of the repository root, one file each in the folder of the argument,
# readable by the operator alone: 32 hexadecimal characters each, over the floor of 15. An existing file stays as it was,
# because the volume of the database keeps the passwords it was born with.
set -eu
folder="${1:?diga a pasta dos arquivos de senha}"
mkdir -p "$folder"
umask 077
for name in postgres_password owner_password app_password; do
  [ -e "$folder/$name" ] || openssl rand -hex 16 > "$folder/$name"
done
