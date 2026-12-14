#!/usr/bin/env bash
# The whole installation by the compose of the repository root (issue 1111), as an operator brings it up: throwaway files of
# TLS and custody and the passwords of tools/database/new_secrets.sh, closed to others as an operator keeps them, `up --wait`,
# and then the core answering /status as ready over its own TLS. Nightly only: building the language service folder takes
# most of the time.
# What it made, containers, volumes and files, goes away at the end, whatever the outcome; with --keep, in CI, it stays up
# for the steps after it (zap.sh), and the runner goes away with the job.
set -euo pipefail

case "${1:-}" in
  "" | --keep) ;;
  *) echo "uso: compose_up.sh [--keep]"; exit 1 ;;
esac

root="$(cd "$(dirname "$0")/../.." && pwd)"
work="$(mktemp -d)"
compose=(docker compose --project-directory "$root" --env-file "$work/env")
READY_SECONDS=180

finish() {
  "${compose[@]}" down --volumes --remove-orphans > /dev/null 2>&1 || true
  rm -rf "$work"
}
[[ "${1:-}" = --keep ]] || trap finish EXIT

report() {
  echo "$1"
  "${compose[@]}" ps --all || true
  "${compose[@]}" logs --no-color --tail 60 || true
  exit 1
}

key() { openssl req -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes "$@" 2> /dev/null; }

# The authority signs the server's certificate for the name the core reaches it by; its key does not outlive the script.
mkdir "$work/tls-banco" "$work/nucleo"
(
  umask 077
  cd "$work/tls-banco"
  key -x509 -days 1 -subj /CN=cdg-ci-autoridade -keyout root.key -out root.crt
  key -subj /CN=database -keyout server.key -out server.csr
  echo subjectAltName=DNS:database > san.ext
  openssl x509 -req -in server.csr -CA root.crt -CAkey root.key -CAcreateserial -days 1 -extfile san.ext -out server.crt 2> /dev/null
  rm root.key root.srl server.csr san.ext
  cd "$work/nucleo"
  key -x509 -days 1 -subj /CN=localhost -addext subjectAltName=IP:127.0.0.1 -keyout tls.key -out tls.crt
  head -c 32 /dev/urandom | base64 > chave
  : > rotulos
  printf '1:%s\n' "$(head -c 32 /dev/urandom | base64)" > epocas
)

sh "$root/tools/database/new_secrets.sh" "$work/segredos"

grep -v -E '^(SECRETS_DIR|DATABASE_TLS_DIR|CORE_FILES_DIR|INSTALLATION_ID)=' "$root/.env.example" > "$work/env"
printf 'SECRETS_DIR=%s\nDATABASE_TLS_DIR=%s\nCORE_FILES_DIR=%s\nINSTALLATION_ID=%s\n' \
  "$work/segredos" "$work/tls-banco" "$work/nucleo" "$(cat /proc/sys/kernel/random/uuid)" >> "$work/env"

"${compose[@]}" up --detach --wait --build || report "o compose não subiu a instalação"

for _ in $(seq "$READY_SECONDS"); do
  if curl --silent --cacert "$work/nucleo/tls.crt" https://127.0.0.1:5000/status | grep -qF '"ready":true'; then
    echo "a instalação subiu pelo compose da raiz e o núcleo responde pronto"
    exit 0
  fi
  sleep 1
done
report "o núcleo não respondeu pronto em ${READY_SECONDS} s"
