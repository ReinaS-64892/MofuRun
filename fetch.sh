#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

if [[ -z ${Uni:-} ]]; then
    git submodule update --init --recursive --jobs 6 -- Unilacrum
fi

# Only the top-level packages are compiled. Some nested modules use SSH URLs.
# Older fetch.sh checkouts may have no origin for fetching future pins.
git submodule init -- upstream
git submodule foreach --quiet '
    case "$sm_path" in
        upstream/*)
            if test -n "$(git status --porcelain)"; then
                echo "Expected clean $sm_path" >&2
                exit 1
            fi
            if ! git remote get-url origin >/dev/null 2>&1; then
                git remote add origin "$(git -C "$toplevel" config "submodule.$name.url")"
            fi
            ;;
    esac
'
git submodule update --checkout --jobs 6 -- upstream
