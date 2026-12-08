#!/usr/bin/env bash
# PreToolUse hook (Bash): refuse `git commit` while the current branch is `dev`.
# Claude must work on a feature branch; see "Branching" in CLAUDE.md.
set -euo pipefail

command=$(jq -r '.tool_input.command // empty')

# Match `git commit` anywhere in the command, including `git -C <dir> commit`
# and chained forms such as `git add . && git commit -m ...`.
if ! grep -Eq '(^|[;&|[:space:](])git([[:space:]]+-C[[:space:]]+[^[:space:]]+)?[[:space:]]+commit([[:space:]]|$)' <<<"$command"; then
  exit 0
fi

branch=$(git -C "${CLAUDE_PROJECT_DIR:-.}" branch --show-current 2>/dev/null || true)
if [[ "$branch" != "dev" ]]; then
  exit 0
fi

jq -n '{
  hookSpecificOutput: {
    hookEventName: "PreToolUse",
    permissionDecision: "deny",
    permissionDecisionReason: "Committing to dev is not allowed. Create a feature branch off an up-to-date dev first, named <type>/<issue#>-<slug> (e.g. feat/85-frozen-bucketing; types: feat, fix, chore, docs, test), then commit there. See Branching in CLAUDE.md."
  }
}'
