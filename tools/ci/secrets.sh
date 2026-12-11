#!/usr/bin/env bash
# Secrets in the history, by gitleaks with the rules of .gitleaks.toml. The argument picks the
# history: a base reads <base>..HEAD, every commit of the pull request, merged ones included;
# --head-only reads the history of HEAD alone (the push to main, #722); none reads every branch
# of the clone (the schedule). A finding names rule, file:line and commit, never the value, and a
# `gitleaks:allow` comment in the scanned files dispenses nothing.
set -uo pipefail

config=.gitleaks.toml
[ -f "$config" ] || { echo "falta $config, com as regras de segredos do repositório"; exit 1; }

case "${1:-}" in
  "") scope=(); where="o histórico inteiro" ;;
  --head-only) scope=(--log-opts=HEAD); where="o histórico de HEAD" ;;
  *) scope=("--log-opts=$1..HEAD"); where="$1..HEAD" ;;
esac
# gitleaks reads nothing and passes when git log fails, so a base that does not exist fails here.
if [ -n "${1:-}" ] && [ "$1" != --head-only ] \
  && ! git rev-parse -q --verify "$1^{commit}" >/dev/null; then
  echo "a base $1 não existe neste clone; nada foi lido"
  exit 1
fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
printf '%s\n' '{{- range . }}{{ .RuleID }} {{ .File }}:{{ .StartLine }}' \
  '{{- printf " %.7s" .Commit }}' '{{ end -}}' > "$work/template"

gitleaks git --redact --no-banner --no-color --ignore-gitleaks-allow --config="$config" \
  --exit-code=2 --report-format=template --report-template="$work/template" \
  --report-path="$work/report" "${scope[@]}" > "$work/log" 2>&1
status=$?

case $status in
  0) echo "nenhum segredo em $where" ;;
  2)
    echo "segredo(s) em $where (regra, arquivo:linha, commit):"
    cat "$work/report"
    echo "troque o segredo e reescreva o histórico; marcador sintético só se for ZQX-<...> inteiro"
    exit 1
    ;;
  *)
    echo "o gitleaks falhou sem relatório (saída $status) ao ler $where:"
    tail -n 20 "$work/log"
    exit 1
    ;;
esac
