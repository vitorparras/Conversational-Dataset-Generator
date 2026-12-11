#!/bin/sh
# Creates the database, its owner and the application role. The passwords come from the environment
# and reach the server through psql's \getenv, never through a command line another process can read.
set -e
# The compose hands each secret over as a file under /run/secrets, named by the variable with _FILE.
if [ -n "${DATABASE_OWNER_PASSWORD_FILE:-}" ]; then DATABASE_OWNER_PASSWORD="$(cat "$DATABASE_OWNER_PASSWORD_FILE")"; fi
if [ -n "${DATABASE_APP_PASSWORD_FILE:-}" ]; then DATABASE_APP_PASSWORD="$(cat "$DATABASE_APP_PASSWORD_FILE")"; fi
export DATABASE_OWNER_PASSWORD DATABASE_APP_PASSWORD
: "${DATABASE_OWNER_PASSWORD:?DATABASE_OWNER_PASSWORD ausente: defina a senha do papel owner}"
: "${DATABASE_APP_PASSWORD:?DATABASE_APP_PASSWORD ausente: defina a senha do papel app}"

psql -v ON_ERROR_STOP=1 --no-psqlrc --username "${POSTGRES_USER:-postgres}" --dbname postgres <<'SQL'
\getenv owner_password DATABASE_OWNER_PASSWORD
\getenv app_password DATABASE_APP_PASSWORD

CREATE ROLE owner LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS
    PASSWORD :'owner_password';
CREATE ROLE app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS
    PASSWORD :'app_password';

CREATE DATABASE cdg OWNER owner;
REVOKE ALL ON DATABASE cdg FROM PUBLIC;
GRANT CONNECT ON DATABASE cdg TO app;

\connect cdg
CREATE EXTENSION pgaudit;
ALTER SCHEMA public OWNER TO owner;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO app;
SQL

# Over the network the server only takes encrypted connections: every host line becomes hostssl.
sed -i -E 's/^host([[:space:]])/hostssl\1/' "$PGDATA/pg_hba.conf"
