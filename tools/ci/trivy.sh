#!/usr/bin/env bash
# The whole tree by trivy, in two passes: vulnerable locks at every severity, dev dependencies
# included, then secrets and misconfiguration at HIGH and CRITICAL. A finding passes only if
# .trivyignore.yaml accepts it on a path, with a deadline (expired_at) and a reason (statement);
# an expired entry stops applying. Trivy would take an entry without any of them, forever, so this
# script refuses it first, and lists every accepted risk, since trivy lists only the
# vulnerabilities. A secret is shown masked. No source leaves the machine: trivy only downloads
# its databases, with telemetry and the version check off.
set -uo pipefail

ignore=.trivyignore.yaml
[ -f "$ignore" ] || { echo "falta $ignore, com os riscos aceitos e o prazo de cada um"; exit 1; }

# POSIX awk (the runner has mawk): one entry starts at `- <key>:`; `paths` may be a block list.
accepted=$(awk '
  function fail(message) { print FILENAME ":" FNR ": " message; bad = 1 }
  function finish(  key) {
    if (!open) return
    for (key in need) if (!(key in seen) || (seen[key] == "" && !(key == "paths" && items)))
      fail("o risco " (seen["id"] == "" ? "sem id" : seen["id"]) " não tem " key)
    if (seen["paths"] == "") seen["paths"] = listed
    printf "  %s em %s, até %s: %s\n", seen["id"], seen["paths"], seen["expired_at"], \
      seen["statement"] > out
    split("", seen); open = 0; items = 0; listed = ""
  }
  BEGIN { need["id"]; need["paths"]; need["expired_at"]; need["statement"]; out = "/dev/stdout" }
  /^[[:space:]]*(#.*)?$/ { next }
  /^[^[:space:]-]/ {
    finish(); section = $0; sub(/:.*/, "", section)
    if (section !~ /^(vulnerabilities|secrets|misconfigurations)$/)
      fail("seção desconhecida: " section)
    next
  }
  {
    line = $0
    if (line ~ /^[[:space:]]*- [a-z_]+:/) { finish(); open = 1; sub(/^[[:space:]]*- /, "", line) }
    else sub(/^[[:space:]]+/, "", line)
    if (line ~ /^- /) { sub(/^- /, "", line); listed = listed (items++ ? ", " : "") line; next }
    if (line !~ /^[a-z_]+:/ || !open) { fail("linha fora do formato: " $0); next }
    key = line; sub(/:.*/, "", key)
    value = line; sub(/^[a-z_]+:[[:space:]]*/, "", value)
    if (!(key in need)) { fail("chave desconhecida: " key); next }
    seen[key] = value
  }
  END { finish(); exit bad }
' "$ignore")
if [ $? -ne 0 ]; then
  grep -v '^  ' <<< "$accepted"
  echo "todo risco aceito em $ignore tem id, paths, expired_at e statement, e nada mais"
  exit 1
fi
echo "riscos aceitos em $ignore: $(grep -c '^  ' <<< "$accepted")"
[ -n "$accepted" ] && echo "$accepted"

common=(--ignorefile "$ignore" --show-suppressed --exit-code 1 --disable-telemetry
  --skip-version-check --no-progress --skip-dirs .verify-code --skip-dirs "**/.venv"
  --skip-dirs "**/bin" --skip-dirs "**/obj")

trivy fs --scanners vuln --include-dev-deps "${common[@]}" .
vulnerabilities=$?
trivy fs --scanners secret,misconfig --severity HIGH,CRITICAL "${common[@]}" .
others=$?

failed=0
if [ "$vulnerabilities" -ne 0 ]; then
  echo "dependência vulnerável sem risco aceito, ou o trivy falhou (saída $vulnerabilities)"
  failed=1
fi
if [ "$others" -ne 0 ]; then
  echo "segredo ou configuração HIGH/CRITICAL sem risco aceito, ou o trivy falhou (saída $others)"
  failed=1
fi
[ "$failed" -eq 0 ] && echo "nenhum achado do trivy em aberto"
exit "$failed"
