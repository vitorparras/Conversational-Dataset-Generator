#!/usr/bin/env bash
# The passive baseline of OWASP ZAP over the core that compose_up.sh --keep left up (issue 1141), at night: the spider
# walks the core for a minute without logging in, and only the passive rules judge what came back; nothing is attacked.
# An alert at WARN or FAIL fails, and so does ZAP not finishing, unless tools/ci/zap-regras.tsv lowers its rule to IGNORE
# or INFO with a reason that cites an issue (#n) or a decision (decisão NNNN). This script refuses any other line before
# the scan and lists every exception. The reports in HTML, JSON and Markdown stay in the folder whatever the outcome.
# ZAP takes any certificate of the target; the check against the authority is compose_up.sh's, by curl --cacert.
set -uo pipefail

[[ $# -eq 1 ]] || { echo "uso: zap.sh <pasta dos relatórios>"; exit 1; }
out=$1
rules=tools/ci/zap-regras.tsv
image=ghcr.io/zaproxy/zaproxy:2.17.1@sha256:d0fa70b1d435b883ed66ab97f8b50a5406dc75e9fbaeef80a8884293c8f9437c

[[ -f "$rules" ]] || { echo "falta $rules, com as regras rebaixadas e o motivo de cada uma"; exit 1; }

# The form of -c in zap-baseline.py (id, level, name, message), closed: ZAP reads a line that starts with # as a comment
# and any other as a rule, so an indented comment fails here instead of breaking the scan.
accepted=$(LC_ALL=C awk -F '\t' '
  function fail(message) { print FILENAME ":" FNR ": " message; bad = 1 }
  { sub(/\r$/, "") }
  /^#/ || /^[ \t]*$/ { next }
  NF != 4 || $1 !~ /^[0-9]+$/ || $2 !~ /^(IGNORE|INFO)$/ || $3 !~ /^\(.+\)$/ {
    fail("linha fora do formato id<tab>IGNORE ou INFO<tab>(nome)<tab>motivo: " $0); next
  }
  $4 !~ /#[0-9]+/ && $4 !~ /decisão [0-9][0-9][0-9][0-9]/ {
    fail("a regra " $1 " não traz motivo que cite uma issue (#n) ou uma decisão (decisão NNNN)"); next
  }
  $1 in seen { fail("a regra " $1 " se repete"); next }
  { seen[$1]; printf "  %s %s %s: %s\n", $1, $2, $3, $4 }
  END { exit bad }
' "$rules")
if [[ $? -ne 0 ]]; then
  grep -v '^  ' <<< "$accepted"
  echo "toda regra em $rules é rebaixada a IGNORE ou INFO com motivo que cita issue ou decisão, e nada mais"
  exit 1
fi
echo "exceções em $rules: $(grep -c '^  ' <<< "$accepted")"
[[ -n "$accepted" ]] && echo "$accepted"

mkdir -p "$out" && cp "$rules" "$out/regras.tsv" || { echo "não foi possível preparar $out"; exit 1; }
# ZAP writes the reports as its own user, not the runner's.
chmod a+rwx "$out"
docker run --rm --network host -v "$(cd "$out" && pwd):/zap/wrk:rw" "$image" \
  zap-baseline.py -t https://127.0.0.1:5000 -c regras.tsv -r relatorio.html -J relatorio.json -w relatorio.md
code=$?
case $code in
  0) echo "nenhum alerta do ZAP em aberto"; exit 0 ;;
  1 | 2) echo "alerta do ZAP em FAIL ou WARN sem regra rebaixada em $rules (saída $code)" ;;
  *) echo "o ZAP não concluiu a varredura (saída $code)" ;;
esac
exit 1
