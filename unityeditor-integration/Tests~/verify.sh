#!/usr/bin/env bash
# SPDX-License-Identifier: MPL-2.0
# Uses the real CLI and a fake publisher. No login or avatar upload.
set -euo pipefail
umask 077
cd "$(dirname "$0")/../.."
mofu=$PWD
# Hold the lock across both Editor invocations, including project import.
exec 9<unityeditor-integration/Tests~/verify.sh
flock -n 9 || { echo "MofuRun Unity verification is already running." >&2; exit 1; }
: "${VRC_PACKAGES:?Specify the directory containing com.vrchat.base and com.vrchat.avatars}"
test -f unityeditor-integration/Binary~/Linux-x86_64/MofuRun.dll
work=$(mktemp -d "${TMPDIR:-/tmp}/mfr-verify.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
cp -r "$VRC_PACKAGES"/com.vrchat.{base,avatars} "$work/"
export VRC_PACKAGES="$work" TMPDIR="$work"
cd "${Uni:-Unilacrum}"
source checks/LocalAvatar/project.sh
create_local_avatar_project sdk
unity+=(-job-worker-count 2)
ln -s "$mofu/unityeditor-integration" "$project/Packages/net.rs64.mofurun.unity"
mkdir -p "$work/fbx" "$project/Assets/Editor/Smoke"
python3 checks/FbxFixtures/create.py "$work/fbx"
python3 checks/FbxFixtures/humanoid.py "$work/fbx"
cp "$work"/fbx/Human.fbx* "$project/Assets/"
lil="$project/Packages/jp.lilxyzw.liltoon"
mkdir -p "$lil/Shader"
cp -r "$mofu/upstream/lilToon/Assets/lilToon/Shader/Includes" "$lil/Shader/"
cp "$mofu/upstream/lilToon/LICENSE" "$lil/"
cp "$mofu/unityeditor-integration/Tests~/"{Progress,Upload}Smoke.cs "$project/Assets/Editor/Smoke/"
echo '{"reference":"MofuRun.Unity.Upload.Editor"}' > "$project/Assets/Editor/Smoke/Upload.asmref"
import_local_avatar_sdk || { tail -80 "$project/import.log"; exit 1; }
# Exercise package-relative includes even if the host has a stale override.
export ULAC_BUILTIN_SHADERS="$work/missing-includes"
run_local_avatar_editor -logFile "$project/smoke.log" -executeMethod UploadSmoke.Run ||
    { tail -80 "$project/smoke.log"; exit 1; }
grep "^MFR_PROGRESS_OK" "$project/smoke.log"
if grep -F "Cannot get non-existing progress id" "$project/smoke.log"; then exit 1; fi
grep -E '^(MFR_SCENE_SAVE_OK|Skipping automatic Local Test)' "$project/smoke.log"
grep '^MFR_UPLOAD_OFFLINE_OK' "$project/smoke.log"
