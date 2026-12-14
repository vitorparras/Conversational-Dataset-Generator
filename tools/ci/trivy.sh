#!/usr/bin/env bash
# The whole tree by trivy, in two passes: vulnerable locks at every severity, dev dependencies
# included, then secrets and misconfiguration at HIGH and CRITICAL. A finding passes only if
# .trivyignore.yaml accepts it on a path, with a deadline (expired_at) and a reason (statement);
# an expired entry stops applying. Trivy would take an entry without any of them, forever, so this
# script refuses it first, and any entry out of the closed form below, and lists every accepted
# risk, since trivy lists only the vulnerabilities. A secret is shown masked. No source leaves the
# machine: trivy only downloads its databases, with telemetry and the version check off.
# With --images, at night, it scans the built images instead: each fails at HIGH and CRITICAL with
# a fix (the base carries unfixed ones every night), and leaves its CycloneDX SBOM and its license
# table in the folder, as artifacts that fail only when trivy cannot write them.
set -uo pipefail

usage="uso: trivy.sh [--images <pasta> <imagem>...]"
if [[ $# -gt 0 ]]; then
  [[ "$1" = --images ]] && [[ $# -ge 3 ]] || { echo "$usage"; exit 1; }
  out=$2
  shift 2
fi

ignore=.trivyignore.yaml
[[ -f "$ignore" ]] || { echo "falta $ignore, com os riscos aceitos e o prazo de cada um"; exit 1; }

# Trivy would also take exceptions from these files and from inline comments; only $ignore counts.
for config in trivy.yaml trivy-secret.yaml; do
  [[ -e "$config" ]] && { echo "$config não entra: o trivy só lê exceção de $ignore"; exit 1; }
done
# .verify-code is left out at the root only, as trivy's --skip-dirs below; the others at any level.
shopt -s dotglob nullglob
roots=()
for entry in ./*; do [[ "$entry" = ./.verify-code ]] || roots+=("$entry"); done
shopt -u dotglob nullglob
inline=$(grep -rlIE --exclude-dir=.git --exclude-dir=.venv --exclude-dir=bin --exclude-dir=obj \
  '(trivy|tfsec)[:]ignore:[^[:space:]]' "${roots[@]}")
[[ $? -gt 1 ]] && { echo "a busca por comentário trivy:ignore ou tfsec:ignore falhou"; exit 1; }
inline=$(grep -vxF "./$ignore" <<< "$inline")
if [[ -n "$inline" ]]; then
  echo "$inline"
  echo "comentário trivy:ignore ou tfsec:ignore não entra: o risco aceito vai para $ignore"
  exit 1
fi

# POSIX awk (the runner has mawk). A closed grammar, not a YAML reader: a section at column 0,
# `  - key: value` opens an entry, `    key: value` continues it, `      - path` lists a path;
# id, path and date in safe characters, statement as one plain line. YAML reads any other form
# in ways this script would not see (a block scalar swallows the next keys), so it fails.
accepted=$(LC_ALL=C awk -v today="$(date -u +%F)" -v q="'" '
  function fail(message) { print FILENAME ":" FNR ": " message; bad = 1 }
  function name() { return "id" in seen && seen["id"] != "" ? seen["id"] : "sem id" }
  function null(value) {
    value = tolower(value); return value == "" || value == "~" || value == "null"
  }
  function item(path) {
    sub(/^ +/, "", path); sub(/ +$/, "", path)
    if (path ~ /^".*"$/ || path ~ ("^" q ".*" q "$")) path = substr(path, 2, length(path) - 2)
    if (null(path) || path !~ /^[A-Za-z0-9._\/-]+$/)
      fail("o risco " name() " não traz um caminho exato: " path)
    listed = listed (items++ ? ", " : "") path
  }
  function field(line,  value, count, parts, i) {
    if (line !~ /^[a-z_]+:( .*)?$/) { fail("linha fora do formato: " $0); return }
    last = line; sub(/:.*/, "", last)
    value = line; sub(/^[a-z_]+:/, "", value); sub(/^ +/, "", value); sub(/ +$/, "", value)
    if (!(last in need)) { fail("chave desconhecida: " last); return }
    if (last in seen) { fail("o risco " name() " repete " last); return }
    seen[last] = ""
    if (null(value)) return
    if (last == "id" && value !~ /^[A-Za-z0-9][A-Za-z0-9._-]*$/)
      fail("o risco tem id fora do formato: " value)
    else if (last == "expired_at" &&
        value !~ /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]$/)
      fail("o risco " name() " tem expired_at fora do formato AAAA-MM-DD")
    else if (last == "statement" && (value !~ /^[A-Za-z0-9]/ || index(value, " #") ||
        index(value, ": ") || value ~ /:$/))
      fail("o risco " name() " não traz statement como texto simples de uma linha")
    if (last != "paths") { seen[last] = value; return }
    if (value !~ /^\[.*\]$/) { fail("o risco " name() " não traz paths como lista"); return }
    inline = 1; value = substr(value, 2, length(value) - 2)
    if (value ~ /^ *$/) return
    count = split(value, parts, ",")
    for (i = 1; i <= count; i++) item(parts[i])
  }
  function finish(  key) {
    if (!open) return
    seen["paths"] = listed
    for (key in need) if (seen[key] == "") fail("o risco " name() " não tem " key)
    printf "  %s em %s, %s %s: %s\n", seen["id"], seen["paths"], \
      (seen["expired_at"] <= today ? "venceu em" : "até"), seen["expired_at"], seen["statement"]
    split("", seen); open = 0; items = 0; inline = 0; listed = ""; last = ""
  }
  BEGIN { need["id"]; need["paths"]; need["expired_at"]; need["statement"] }
  { sub(/\r$/, "") }
  # YAML also breaks a line at a lone CR, NEL, LS and PS, where a comment could hide an entry.
  index($0, "\r") || index($0, "\302\205") || index($0, "\342\200\250") ||
      index($0, "\342\200\251") {
    fail("linha com quebra que só o YAML vê (CR, NEL, LS ou PS)"); next
  }
  /^ *(#.*)?$/ { next }
  /\t/ { fail("linha com tab: " $0); next }
  /^[^ ]/ {
    finish(); section = ""
    if ($0 !~ /^[a-z]+:$/) { fail("linha fora do formato: " $0); next }
    section = $0; sub(/:$/, "", section)
    if (section !~ /^(vulnerabilities|secrets|misconfigurations)$/) {
      fail("seção desconhecida: " section); section = ""
    }
    next
  }
  section != "" && /^  - [^ ]/ { finish(); open = 1; field(substr($0, 5)); next }
  open && /^    [^ ]/ { field(substr($0, 5)); next }
  open && last == "paths" && !inline && /^      - / { item(substr($0, 9)); next }
  { fail("linha fora do formato: " $0) }
  END { finish(); exit bad }
' "$ignore")
if [[ $? -ne 0 ]]; then
  grep -v '^  ' <<< "$accepted"
  echo "todo risco aceito em $ignore tem id, paths, expired_at e statement, e nada mais"
  exit 1
fi
echo "riscos aceitos em $ignore: $(grep -c '^  .*, até [0-9-]*: ' <<< "$accepted")"
[[ -n "$accepted" ]] && echo "$accepted"

common=(--disable-telemetry --skip-version-check --no-progress)
judged=(--ignorefile "$ignore" --show-suppressed --exit-code 1 "${common[@]}")
failed=0

if [[ -n "${out:-}" ]]; then
  mkdir -p "$out"
  for image in "$@"; do
    name=${image//[:\/@]/-}
    trivy image --scanners vuln --severity HIGH,CRITICAL --ignore-unfixed "${judged[@]}" "$image"
    code=$?
    if [[ "$code" -ne 0 ]]; then
      echo "$image: vulnerabilidade HIGH/CRITICAL com correção sem risco aceito, ou o trivy falhou (saída $code)"
      failed=1
    fi
    trivy image --format cyclonedx --output "$out/$name.cdx.json" "${common[@]}" "$image"
    code=$?
    [[ "$code" -ne 0 ]] && { echo "$image: o trivy não gerou o SBOM (saída $code)"; failed=1; }
    trivy image --scanners license --format table --output "$out/$name-licencas.txt" "${common[@]}" "$image"
    code=$?
    [[ "$code" -ne 0 ]] && { echo "$image: o trivy não gerou a tabela de licenças (saída $code)"; failed=1; }
  done
  [[ "$failed" -eq 0 ]] && echo "nenhum achado do trivy em aberto"
  exit "$failed"
fi

skipped=(--skip-dirs .verify-code --skip-dirs "**/.venv" --skip-dirs "**/bin" --skip-dirs "**/obj")
trivy fs --scanners vuln --include-dev-deps "${judged[@]}" "${skipped[@]}" .
vulnerabilities=$?
trivy fs --scanners secret,misconfig --severity HIGH,CRITICAL "${judged[@]}" "${skipped[@]}" .
others=$?

if [[ "$vulnerabilities" -ne 0 ]]; then
  echo "dependência vulnerável sem risco aceito, ou o trivy falhou (saída $vulnerabilities)"
  failed=1
fi
if [[ "$others" -ne 0 ]]; then
  echo "segredo ou configuração HIGH/CRITICAL sem risco aceito, ou o trivy falhou (saída $others)"
  failed=1
fi
[[ "$failed" -eq 0 ]] && echo "nenhum achado do trivy em aberto"
exit "$failed"
