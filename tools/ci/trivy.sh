#!/usr/bin/env bash
# The whole tree by trivy, in two passes: vulnerable locks at every severity, then secrets and
# misconfiguration at HIGH and CRITICAL. A finding passes only if .trivyignore.yaml accepts it
# with a deadline (expired_at) and a reason (statement); an expired entry stops applying, and the
# accepted ones are listed, never hidden. A secret is shown masked. No source leaves the machine:
# trivy only downloads its databases, with telemetry and the version check off.
set -uo pipefail

ignore=.trivyignore.yaml
[ -f "$ignore" ] || { echo "falta $ignore, com os riscos aceitos e o prazo de cada um"; exit 1; }

common=(--ignorefile "$ignore" --show-suppressed --exit-code 1 --disable-telemetry
  --skip-version-check --no-progress --skip-dirs .verify-code --skip-dirs "**/.venv"
  --skip-dirs "**/bin" --skip-dirs "**/obj")

trivy fs --scanners vuln "${common[@]}" .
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
