#!/usr/bin/env bash
# A pull request only adds migrations, named AAAAMMDDHHMM-nome.sql and sorted after every one the
# base has; a published migration is never edited, deleted or renamed.
# Usage: bash tools/ci/migration_order.sh <base>
set -uo pipefail
export LC_ALL=C
base=${1:?uso: migration_order.sh <base> (por exemplo, origin/main)}
folder=core/src/Core.Persistence/Migrations/Sql
names() { grep '\.sql$' | sed 's|.*/||'; }
# Lowercase "a" keeps every change but an addition; without renames, a rename is a deletion.
added=$(git diff --name-only --diff-filter=A "$base...HEAD" -- "$folder") &&
  published=$(git ls-tree -r --name-only "$base" -- "$folder/") &&
  changed=$(git diff --name-only --no-renames --diff-filter=a "$base...HEAD" -- "$folder") ||
  { echo "a leitura das migrações contra a base falhou"; exit 1; }
last=$(names <<<"$published" | sort | tail -n 1)
found=0
while IFS= read -r name; do
  echo "$name: migração publicada não se altera; a mudança vai numa migração nova"
  found=1
done < <(names <<<"$changed")
while IFS= read -r name; do
  if [[ ! $name =~ ^[0-9]{12}-[^/]+\.sql$ ]]; then
    echo "$name: a migração nova leva o nome AAAAMMDDHHMM-nome.sql"
    found=1
  elif [[ ! $name > $last ]]; then
    echo "$name: ordena antes de $last, que a base já tem; traga o main e renomeie para depois"
    found=1
  fi
done < <(names <<<"$added")
[[ "$found" = 0 ]] || exit 1
echo "$(names <<<"$added" | grep -c .) migrações novas, todas depois das $(names <<<"$published" | grep -c .) da base"
