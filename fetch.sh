#!/bin/bash
set -eu
cd "$(dirname "$0")"
fetch() {
    local path="upstream/${1#*/}"
    if [ ! -d "$path/.git" ]; then
        git init -q "$path"
    fi
    # Only advance a clean checkout of the previous known pin. Do not
    # move a local branch or overwrite a developer's work or ignored files.
    local head
    head=$(git -C "$path" rev-parse --verify -q HEAD || true)
    if [[ -z $head || ( -n ${3:-} && $head == "$3" ) ]]; then
        if [[ -n $(git -C "$path" status --porcelain) ]]; then
            echo "Expected clean $path before fetching $2" >&2
            exit 1
        fi
        git -C "$path" fetch --depth=1 "https://github.com/$1.git" "$2"
        git -C "$path" checkout -q --detach --no-overwrite-ignore "$2"
    fi
    if [[ $(git -C "$path" rev-parse HEAD) != "$2" || -n $(git -C "$path" status --porcelain) ]]; then
        echo "Expected clean $path at $2" >&2
        exit 1
    fi
}
fetch bdunderscore/ndmf ad7ab8b0ea2f2a3e88f9395dd01739876a19259e
fetch bdunderscore/modular-avatar 386858d56416aa4f5250f7235ed183e5922c2531
fetch anatawa12/AvatarOptimizer 46884ed4f21d7bc6848df5aaeaf6a3fdff4b98de
# TTT v1.1.0-beta.9 and TTC v0.3.0-beta.2 (previous pins v1.0.2 and v0.2.0)
fetch ReinaS-64892/TexTransTool 177072a06fcf46df831dc2e574a632c7b75caa81 741b7dc3febc1d77269f267f4cf139db0f12492a
fetch ReinaS-64892/TexTransCore 63b26ad343e6129c010c0fe1e8d6ccbfb775de8d d2d0db32cb60d25bc21b1b56b3c7d2f3a230f3bd
fetch ReinaS-64892/TTCE-Wgpu cbe610c3c991fdb18c64fd3b8ec19d5c9ddb44d2
fetch ReinaS-64892/ReinaS-P-Angels-Stealers-Utility b5a834e1f7801285bc24aac06718ad13f67ca145
fetch aoyonn/FaceTune ed60392bea9a8c37308321002ab9d29205ed80ab
fetch ReinaS-64892/ReinaS-lilToonNDMFUtility f6ddb0a3c19f2a411bc3601ac27d6d35089a1b4a
fetch suzuryg/face-emo 5422b15de581427ee055e2ae9762f0b1649416be
fetch lilxyzw/lilToon e698a2f791bd28dd1aabf227c74f14bedeca3587
fetch Narazaka/set-active-on-build 70d89e05f7ae1683012ff7f358d7ca8c5a0109cf
fetch Narazaka/AddPBCollider c8e0171020a64c2f5e35c1f7e6a1c83d8faa05ef
fetch Narazaka/ExcludeChildBones 415454c31e7203b41bbd309bbeda433c76ce4b78
fetch Narazaka/AddMaterialSlots c8f9ce0b424e2dfa80f924ccd3cc747d462af72a
fetch Narazaka/ChangeRenderQueue 0815a9b15d3d3e87d138b55fa6f4e727566e31ee
fetch Narazaka/FloorAdjuster 4fd129758e8974d6f2239f48e5dc1ba3e430247a
fetch nekobako/BlendShapeModifier bfdbc228f0a20bcc4aedec9d9eac4d92a95718e6
fetch nekobako/BoneWeightModifier c8402156e1b5dcf06e73bc86b920d909f940bfc4
fetch nekobako/BlinkSuppressor bef4a16cd30031ebb96ad092a8b84fbe9b07309c
fetch nekobako/GestureWeightSmoothing e3bb68cd690740dc9cfcd7d5f83f803a1a3c5bcc
fetch lilxyzw/lilAnythingReplacer 3b8e643243aa8c8eb78fbc6b4c162a50643d6010
fetch lilxyzw/lilOutlineSmoother 40285b98d7ddfaa1de51868adbb808a0d8496e1c
fetch Rerigferl/shader-fallback-overwriter 96f3d25cff954bd5adc060072f1e99a4c295e001
fetch puk06/Texture-Replacer 255f8681f9626c40ee3d6e8993b280290757a2bb
