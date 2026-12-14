#!/usr/bin/env bash
# Every test project that core/Core.slnx lists under tests/ left a TRX report in <folder>, read by
# the assembly of its tests: a project `dotnet test` left out in silence fails. A project whose file
# says <IsTestProject>false</IsTestProject> is no test project; a listed file missing is one.
# Usage: bash tools/ci/core_test_reports.sh <folder>
set -uo pipefail

folder=$1
solution=core/Core.slnx
ran=$(cat "$folder"/*.trx 2>/dev/null | grep -oE 'codeBase="[^"]*"' \
  | sed -E 's#^codeBase="##; s#"$##; s#.*[/\\]##; s#\.dll$##' | sort -u)
asked=0 missing=0
while IFS= read -r path; do
  grep -qsF '<IsTestProject>false</IsTestProject>' "core/$path" && continue
  name=${path##*/} name=${name%.csproj}
  asked=$((asked + 1))
  if ! grep -qxF "$name" <<< "$ran"; then
    echo "$name: projeto de teste da solução sem relatório em $folder"
    missing=1
  fi
done < <(grep -oE 'Path="[^"]+\.csproj"' "$solution" | sed -E 's#^Path="##; s#"$##; s#\\#/#g' \
  | grep '^tests/')

if [[ "$asked" -eq 0 ]]; then
  echo "$solution não lista projeto de teste: não há o que conferir"
  exit 1
fi
[[ "$missing" -eq 0 ]] && echo "os $asked projetos de teste da solução deixaram relatório em $folder"
exit "$missing"
