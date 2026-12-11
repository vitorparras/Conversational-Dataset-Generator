#!/usr/bin/env bash
# The whole tree by trivy, in two passes: vulnerable locks at every severity, dev dependencies
# included, then secrets and misconfiguration at HIGH and CRITICAL. A finding passes only if
# .trivyignore.yaml accepts it on a path, with a deadline (expired_at) and a reason (statement);
# an expired entry stops applying. Trivy would take an entry without any of them, forever, so this
# script refuses it first, and any entry not in block form, and lists every accepted risk, since
# trivy lists only the vulnerabilities. A secret is shown masked. No source leaves the machine:
# trivy only downloads its databases, with telemetry and the version check off.
set -uo pipefail

ignore=.trivyignore.yaml
[ -f "$ignore" ] || { echo "falta $ignore, com os riscos aceitos e o prazo de cada um"; exit 1; }

# POSIX awk (the runner has mawk). Only the block form: a section line, entries at `- <key>:`,
# plain keys, `paths` inline `[...]` or a block list. Trivy reads flow YAML and quoted keys too,
# where this reader would miss a field, so any other line fails.
accepted=$(awk -v today="$(date -u +%F)" -v q="'" '
  function fail(message) { print FILENAME ":" FNR ": " message; bad = 1 }
  function name() { return seen["id"] == "" ? "sem id" : seen["id"] }
  function blank(value) {
    return value == "" || value == "\"\"" || value == q q || value == "~" || value == "null"
  }
  function item(path) {
    sub(/^[[:space:]]+/, "", path); sub(/[[:space:]]+$/, "", path)
    if (path ~ /^".*"$/ || path ~ ("^" q ".*" q "$")) path = substr(path, 2, length(path) - 2)
    if (blank(path)) fail("o risco " name() " tem um caminho vazio")
    else if (index(path, "*") || index(path, "?"))
      fail("o risco " name() " aceita mais que um caminho exato: " path)
    listed = listed (items++ ? ", " : "") path
  }
  function finish(  key) {
    if (!open) return
    seen["paths"] = listed
    for (key in need) if (seen[key] == "") fail("o risco " name() " não tem " key)
    if (seen["expired_at"] != "" && \
        seen["expired_at"] !~ /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]$/)
      fail("o risco " name() " tem expired_at fora do formato AAAA-MM-DD")
    printf "  %s em %s, %s %s: %s\n", seen["id"], seen["paths"], \
      (seen["expired_at"] < today ? "venceu em" : "até"), seen["expired_at"], seen["statement"]
    split("", seen); open = 0; items = 0; inline = 0; listed = ""
  }
  BEGIN { need["id"]; need["paths"]; need["expired_at"]; need["statement"] }
  /^[[:space:]]*(#.*)?$/ { next }
  /^[^[:space:]]/ {
    finish(); section = ""
    if ($0 !~ /^[a-z]+:[[:space:]]*$/) { fail("linha fora do formato: " $0); next }
    section = $0; sub(/:.*/, "", section)
    if (section !~ /^(vulnerabilities|secrets|misconfigurations)$/) {
      fail("seção desconhecida: " section); section = ""
    }
    next
  }
  {
    line = $0
    if (section != "" && line ~ /^[[:space:]]*- [a-z_]+:/) {
      finish(); open = 1; last = ""; sub(/^[[:space:]]*- /, "", line)
    } else sub(/^[[:space:]]+/, "", line)
    if (line ~ /^- /) {
      if (!open || last != "paths" || inline) { fail("linha fora do formato: " $0); next }
      sub(/^- /, "", line); item(line); next
    }
    if (line !~ /^[a-z_]+:/ || !open) { fail("linha fora do formato: " $0); next }
    last = line; sub(/:.*/, "", last)
    value = line; sub(/^[a-z_]+:[[:space:]]*/, "", value)
    if (!(last in need)) { fail("chave desconhecida: " last); next }
    if (blank(value)) value = ""
    if (last != "paths") { seen[last] = value; next }
    if (value == "") next
    if (value !~ /^\[.*\]$/) { fail("o risco " name() " não traz paths como lista"); next }
    inline = 1; value = substr(value, 2, length(value) - 2)
    if (value ~ /^[[:space:]]*$/) next
    count = split(value, parts, ",")
    for (i = 1; i <= count; i++) item(parts[i])
  }
  END { finish(); exit bad }
' "$ignore")
if [ $? -ne 0 ]; then
  grep -v '^  ' <<< "$accepted"
  echo "todo risco aceito em $ignore tem id, paths, expired_at e statement, e nada mais"
  exit 1
fi
echo "riscos aceitos em $ignore: $(grep -c '^  .*, até [0-9-]*: ' <<< "$accepted")"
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
