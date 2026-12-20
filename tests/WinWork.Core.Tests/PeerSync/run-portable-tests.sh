#!/usr/bin/env bash
# Run the complete exact-source peer/SQLite/Kestrel suite from any current directory.
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
cd "$root"
exec bash scripts/peer-sync-portable-tests.sh "$@"
