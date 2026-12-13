#!/usr/bin/env sh
# The three passwords of the database for the compose of the repository root, one file each in the folder of the argument,
# readable by the operator alone: 32 hexadecimal characters each, over the floor of 15. An existing file stays as it was,
# because the volume of the database keeps the passwords it was born with. The openssl of Windows ends its line with a
# carriage return, which the database would take into the password.
set -eu
folder="${1:?diga a pasta dos arquivos de senha}"
umask 077
mkdir -p "$folder"
for name in postgres_password owner_password app_password; do
  if [ ! -e "$folder/$name" ]; then
    # An assignment stops the script when openssl fails, before an empty file exists to be kept.
    value="$(openssl rand -hex 16)"
    value="$(printf '%s' "$value" | tr -d '\r')"
    [ -n "$value" ]
    printf '%s\n' "$value" > "$folder/$name"
  fi
done
