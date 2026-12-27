#!/usr/bin/env bash
# Restrict Vulkan discovery to Mesa's CPU driver for this process tree only.
set -euo pipefail
if (( $# == 0 )); then
    echo "Usage: $0 COMMAND [ARG ...]" >&2
    exit 2
fi
icd=${LAVAPIPE_ICD:-}
if [[ -z $icd ]]; then
    for file in "$(dirname "$0")/obj/lavapipe/lvp_icd.json" /usr/share/vulkan/icd.d/lvp_icd{,.x86_64}.json; do
        if [[ -r $file ]]; then icd=$file; break; fi
    done
fi
if [[ ! -r $icd || $icd == *:* ]]; then
    echo "Install Mesa Lavapipe (vulkan-swrast or mesa-vulkan-drivers) or set LAVAPIPE_ICD to its JSON file." >&2
    exit 1
fi
export VK_DRIVER_FILES="$(realpath "$icd")"
export VK_ICD_FILENAMES="$VK_DRIVER_FILES"
export WGPU_BACKEND=vulkan
exec "$@"
