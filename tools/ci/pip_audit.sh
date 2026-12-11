#!/usr/bin/env bash
# The locked tree of the language service by pip-audit, the second source of advisories beside
# trivy. `uv export` pins every package, transitive and dev included, so nothing is resolved.
# Platform markers are dropped, so a package locked only for another platform is audited too;
# the requirement named by URL (the language model, outside any index) cannot be audited. Any
# finding fails: pip-audit reads no accepted risk.
set -uo pipefail

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

if ! uv export --locked --all-groups --all-extras --no-emit-project --no-hashes --no-annotate \
  --no-header --format requirements-txt --directory language-service --quiet \
  --output-file "$work/export.txt"; then
  echo "o uv export falhou; não há árvore do serviço a auditar"
  exit 1
fi
sed -E -e 's/ ; .*$//' -e '/^[^ ]+ @ /d' "$work/export.txt" > "$work/requirements.txt"
if ! grep -q '==' "$work/requirements.txt"; then
  echo "o uv export não deu nenhum pacote; nada foi auditado"
  exit 1
fi

# --strict fails on a package pip-audit could not audit.
if ! pip-audit --requirement "$work/requirements.txt" --disable-pip --no-deps --strict \
  --progress-spinner off; then
  echo "vulnerabilidade no serviço, ou o pip-audit falhou: corrija a versão no lock"
  exit 1
fi
echo "serviço: árvore completa auditada pelo pip-audit, nada em aberto"
