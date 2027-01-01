#!/usr/bin/env bash
# The core test projects with a test file marked `Category=<category>`, each by itself and side by
# side, only the tests of that category, with Cobertura and TRX into <folder>. Under the strict
# policy a project whose tests were all skipped (no database, no uv) exits 8 as one that ran none:
# that fails, unless `algum` is given, when it is enough that one project ran a test. `apenas` takes
# the projects named in one argument and `exceto` all the others, so the legs together run each
# project once when `exceto` names every project that has a leg of its own.
# Usage: bash tools/ci/core_tests_by_trait.sh <category> <folder>
#   [algum | apenas|exceto "<project> [<project>...]"]
set -uo pipefail

category=$1 folder=$2 mode=${3:-}
filters=(--filter-trait "Category=$category")
# the real service has a run of its own: the other categories leave it out
[[ "$category" = RealService ]] || filters+=(--filter-not-trait Category=RealService)

projects=() orphans=0
while IFS= read -r name; do
  if [[ -f "core/tests/$name/$name.csproj" ]]; then
    projects+=("$name")
  # fixtures holds the samples of the code rules, which no project builds
  elif [[ "$name" != fixtures ]]; then
    echo "core/tests/$name tem teste marcado Category=$category e não tem $name.csproj"
    orphans=1
  fi
done < <(grep -rlE --include='*.cs' '\[\w*(Fact|Theory)\b' core/tests \
  | xargs -r grep -lF "Trait(\"Category\", \"$category\")" | cut -d/ -f3 | sort -u)
[[ "$orphans" -eq 0 ]] || exit 1
if [[ ${#projects[@]} -eq 0 ]]; then
  echo "nenhum projeto tem teste marcado Category=$category"
  exit 1
fi
if [[ "$mode" = apenas || "$mode" = exceto ]]; then
  read -ra picked <<< "${4:?"$mode pede o nome de um projeto"}"
  others=()
  for name in "${picked[@]}"; do
    if [[ " ${projects[*]} " != *" $name "* ]]; then
      echo "$name não tem teste marcado Category=$category"
      exit 1
    fi
  done
  for name in "${projects[@]}"; do
    [[ " ${picked[*]} " = *" $name "* ]] || others+=("$name")
  done
  if [[ "$mode" = apenas ]]; then projects=("${picked[@]}"); else projects=("${others[@]}"); fi
fi

declare -A running=()
ran=0 failed=0
judge() {
  local pid code
  wait -n -p pid
  code=$?
  case $code in
    0) ran=$((ran + 1)) ;;
    8)
      echo "${running[$pid]}: nenhum teste Category=$category executou (todos pulados ou nenhum)"
      [[ "$mode" = algum ]] || failed=1
      ;;
    *)
      echo "${running[$pid]}: dotnet test terminou com $code"
      failed=1
      ;;
  esac
  unset "running[$pid]"
}

for name in "${projects[@]}"; do
  [[ ${#running[@]} -lt "$(nproc)" ]] || judge
  dotnet test --project "core/tests/$name/$name.csproj" --no-build --coverage \
    --coverage-output-format cobertura --report-xunit-trx "${filters[@]}" \
    --zero-tests-policy strict --results-directory "$folder" &
  running[$!]=$name
done
while [[ ${#running[@]} -gt 0 ]]; do judge; done

if [[ "$ran" -eq 0 ]]; then
  echo "nenhum teste Category=$category executou: o passo não passa vazio"
  exit 1
fi
[[ "$failed" -eq 0 ]] && echo "Category=$category: testes executados em $ran projeto(s)"
exit "$failed"
