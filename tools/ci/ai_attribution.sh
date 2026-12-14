#!/usr/bin/env bash
# Fails when a commit the pull request adds credits an AI assistant: a Co-authored-by trailer that
# names one, or a "Generated with" line. Only commit messages are read, never the PR body.
# Usage: bash tools/ci/ai_attribution.sh <base>
set -uo pipefail
# Byte classes: the grep of Git for Windows fails a UTF-8 class on an emoji such as the robot one.
export LC_ALL=C
base=${1:?uso: ai_attribution.sh <base> (por exemplo, origin/main)}
assistants='claude|anthropic|openai|chatgpt|copilot|gemini|codex|cursor|devin|aider'
# Every space that may indent the trailer: the ASCII ones and the Unicode ones, as UTF-8 bytes.
space=$(printf '[[:space:]\x1c-\x1f]|\xc2[\x85\xa0]|\xe1\x9a\x80|\xe2\x80[\x80-\x8a\xa8\xa9\xaf]|\xe2\x81\x9f|\xe3\x80\x80')
# Every line separator besides \n, as the old Python step split lines (str.splitlines).
separator=$(printf '\r|\x0b|\x0c|\x1c|\x1d|\x1e|\xc2\x85|\xe2\x80[\xa8\xa9]')
credit="^($space)*co-authored-by:.*\\b($assistants)\\b|^[^[:alnum:]]*generated with\\b"
commits=$(git rev-list "$base..HEAD") || { echo "\`git log $base..HEAD\` falhou"; exit 1; }
found=0
count=0
for commit in $commits; do
  count=$((count + 1))
  short=$(git rev-parse --short "$commit")
  while IFS= read -r line; do
    echo "$short: $(sed 's/^[[:space:]]*//; s/[[:space:]]*$//' <<<"$line")"
    found=1
  done < <(git log -1 --format=%B "$commit" | sed -E "s/$separator/\n/g" | grep -iE "$credit")
done
if [[ "$found" = 1 ]]; then
  echo "commit com atribuição a IA (remova a linha e reescreva a mensagem)"
  exit 1
fi
echo "$count commits sem atribuição a IA"
