#!/usr/bin/env bash
# Rebuilds the Chaos browser play page and verifies in Chromium that it starts without errors
# and stands the player on solid ground. A page counts as rebuilt only once verification passes.
#
#   scripts/rebuild-web-page.sh [OUT_DIR] [--picture PATH]
set -euo pipefail
cd "$(dirname "$0")/.."
unset WorldsSource

out_dir=".runtime/web-preview"
verify_args=()
if [[ $# -gt 0 && $1 != --* ]]; then
  out_dir="$1"
  shift
fi
verify_args=("$@")

rusty build --web "$out_dir" --live-debug
python3 scripts/verify-web-page.py "$out_dir" "${verify_args[@]}"
