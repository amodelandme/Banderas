#!/usr/bin/env bash
# `code` shim for processes that don't get VS Code's remote-cli on PATH
# (e.g. Claude Code's shell, which runs inside the extension host).
# The server path contains a commit hash that changes on every VS Code update,
# so resolve the newest one at call time.
set -euo pipefail

cli=$(ls -t /vscode/vscode-server/bin/*/*/bin/remote-cli/code \
            "$HOME"/.vscode-server/bin/*/bin/remote-cli/code 2>/dev/null | head -1 || true)

if [[ -z "$cli" ]]; then
    echo "code-shim: VS Code server CLI not found" >&2
    exit 127
fi

exec "$cli" "$@"
