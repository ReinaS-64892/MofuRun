#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Normal builds treat this check as advisory, e.g. when reusing a cached compiler.
set -euo pipefail
if [[ $OSTYPE != linux* ]]; then
    if [[ ${2:-} == --quiet ]]; then exit 0; fi
    echo "Dependency checks are only available on Linux." >&2
    exit 2
fi

missing=()
packages=()
report_missing() {
    missing+=("$1")
    case " ${packages[*]} " in
        *" $2 "*) ;;
        *) packages+=("$2") ;;
    esac
}
check_command() {
    command -v "$1" >/dev/null || report_missing "$1" "${2:-$1}"
}

check_command git
check_command curl
check_command "${CC:-cc}" base-devel
if [[ $1 != vkd3d ]]; then
    python3 -c 'import sys; sys.exit(sys.version_info < (3, 11))' 2>/dev/null ||
        report_missing 'Python 3.11+' python
    check_command rustc rust
    check_command cargo rust
    dotnet --list-sdks 2>/dev/null | grep '^11\.' >/dev/null ||
        report_missing '.NET 11 SDK' dotnet-sdk
    if [[ $(uname -m) == aarch64 && ${MOFU_TTCE:-true} != false ]]; then
        check_command cmake
        check_command ninja
    fi
fi
if [[ $1 == unity || $1 == vkd3d ]]; then
    for tool in autoreconf automake libtoolize make flex bison pkg-config; do
        check_command "$tool" base-devel
    done
    check_command flock util-linux
    check_command tar
    check_command sha256sum coreutils
    perl -MJSON -e 1 2>/dev/null || report_missing 'Perl JSON (JSON.pm)' perl-json

    # Match the two include layouts accepted by vkd3d's configure script.
    if command -v "${CC:-cc}" >/dev/null && [[ ${MOFU_RID:-} != win-* ]]; then
        read -ra flags <<< "${CPPFLAGS:-}"
        has_header() {
            "${CC:-cc}" "${flags[@]}" -E -x c -include "$1" /dev/null >/dev/null 2>&1
        }
        has_header vulkan/vulkan.h || report_missing 'Vulkan headers (vulkan.h)' vulkan-headers
        for header in spirv.h GLSL.std.450.h; do
            has_header "spirv/unified1/$header" || has_header "vulkan/$header" ||
                report_missing "SPIR-V headers ($header)" spirv-headers
        done
        "${CC:-cc}" -shared -x c /dev/null -lvulkan -o /dev/null 2>/dev/null ||
            report_missing 'Vulkan loader (libvulkan.so)' vulkan-icd-loader
    fi
fi

if (( ${#missing[@]} )); then
    {
        echo 'Missing build dependencies:'
        printf '  - %s\n' "${missing[@]}"
        if [[ -f /etc/arch-release ]]; then
            printf 'Arch Linux: sudo pacman -S --needed %s\n' "${packages[*]}"
        fi
    } >&2
    exit 1
fi
if [[ ${2:-} != --quiet ]]; then echo 'Build dependencies found.'; fi
