#!/bin/bash
set -eu
cd "$(dirname "$0")"
fetch() {
    local path="upstream/${1#*/}"
    if [ ! -d "$path/.git" ]; then
        git init -q "$path"
        git -C "$path" fetch --depth=1 "https://github.com/$1.git" "$2"
        git -C "$path" checkout -q --detach FETCH_HEAD
    fi
    if [[ $(git -C "$path" rev-parse HEAD) != "$2" || -n $(git -C "$path" status --porcelain) ]]; then
        echo "Expected clean $path at $2" >&2
        exit 1
    fi
}
fetch bdunderscore/ndmf ad7ab8b0ea2f2a3e88f9395dd01739876a19259e
fetch bdunderscore/modular-avatar 386858d56416aa4f5250f7235ed183e5922c2531
fetch anatawa12/AvatarOptimizer 46884ed4f21d7bc6848df5aaeaf6a3fdff4b98de
fetch ReinaS-64892/TexTransTool 741b7dc3febc1d77269f267f4cf139db0f12492a
fetch ReinaS-64892/TexTransCore d2d0db32cb60d25bc21b1b56b3c7d2f3a230f3bd
fetch ReinaS-64892/TTCE-Wgpu cbe610c3c991fdb18c64fd3b8ec19d5c9ddb44d2
fetch ReinaS-64892/ReinaS-P-Angels-Stealers-Utility b5a834e1f7801285bc24aac06718ad13f67ca145
fetch aoyonn/FaceTune ed60392bea9a8c37308321002ab9d29205ed80ab
fetch ReinaS-64892/ReinaS-lilToonNDMFUtility f6ddb0a3c19f2a411bc3601ac27d6d35089a1b4a
fetch suzuryg/face-emo 5422b15de581427ee055e2ae9762f0b1649416be
fetch lilxyzw/lilToon e698a2f791bd28dd1aabf227c74f14bedeca3587
