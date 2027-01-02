#!/usr/bin/env python3
# SPDX-License-Identifier: MPL-2.0
"""Offline VRCSDK-CLI fixture. Never starts the SDK or opens a network connection."""
import argparse
import json
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument("--profile", type=int, required=True)
parser.add_argument("--target-platform", choices=["win", "android", "ios"])
parser.add_argument("--json", action="store_true", required=True)
parser.add_argument("--verify", action="store_true")
parser.add_argument("--yes", action="store_true")
parser.add_argument("command", nargs="+")
args = parser.parse_intermixed_args()
cmd = args.command
assert args.profile == 7
assert args.yes == (cmd[:2] == ["avatar", "upload"])
assert args.verify == (cmd == ["status"])
avatar = "avtr_12345678-1234-1234-1234-123456789abc"
result = {"id": avatar, "name": "Test", "releaseStatus": "private"}
if args.verify:
    result = {"authentication": "verified", "displayName": "Offline"}
else:
    assert args.target_platform
    if cmd == ["avatar", "new"] or (cmd[:2] == ["avatar", "info"] and len(cmd) == 3):
        pass
    elif cmd[:4] == ["avatar", "info", "update", avatar]:
        assert json.loads(cmd[4]) == {"name": 'Test "名前"', "description": "line\n2"}
    else:
        assert cmd[:2] == ["avatar", "upload"] and cmd[3] == avatar
        path = Path(cmd[4])
        assert path.is_file()
        if cmd[2] == "bundle":
            assert path.name == args.target_platform + ".vrca"
        else:
            assert cmd[2] == "image" and path.name == "thumbnail.png"
print(json.dumps({"ok": True, "profile": args.profile, "result": result}))
