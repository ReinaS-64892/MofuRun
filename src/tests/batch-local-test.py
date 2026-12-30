#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Exercise report boundaries without Unity assets or a shader toolchain."""
import contextlib
import io
import json
import os
from pathlib import Path
import runpy
import sys
import tempfile
import unittest
from unittest.mock import patch

api = runpy.run_path(str(Path(__file__).resolve().parents[2] / "batch-local-test.py"))


class BatchTests(unittest.TestCase):
    def test_reports(self):
        def worker(command, log, timeout):
            log.write_text("[NDMF] Warning (Root/Body) avtr_secret, Missing playback dependency " +
                           "0123456789abcdef0123456789abcdef in /secret/My Project/Source.cs:line 42\n")
            if command[1] == "--scan-local-test":
                self.assertEqual("--include-sdk-avatars" in command, args.include_sdk_avatars)
                with command[3].open("w") as inventory:
                    for error, avatars in (("Broken /secret/asset: usr_secret", []), (None, []), (None, [
                            dict(Name="secret", Id=str(i)) for i in range(3)])):
                        api["emit"](inventory, dict(Path="/secret/secret.unity", Error=error, Avatars=avatars))
                return 0, 10
            self.assertIn("ULAC_LOCAL_LZMA=fast", command)
            timing = command[command.index("--timings") + 1]
            timing.write_text("import 1\nndmf 6\nend 12\n")
            avatar = command[command.index("--local-test-root") + 1]
            if avatar == "0":
                return 1, 15
            if avatar == "1":
                return None, 1000
            if "--preview-shaders" not in command:
                timing.write_text("import 1\nndmf 6\nmaterials 8\nend 12\n")
                log.write_text("Unsupported avatar shader on material test. /secret/material.mat")
                return 1, 14
            self.assertIn("MFR_PREFER_GPU=1", command)
            self.assertIn("WGPU_BACKEND=vulkan", command)
            self.assertNotIn(api["ROOT"] / "with-lavapipe.sh", command)
            log.write_text('[TTCE-Wgpu] Adapter : \nAdapterInfo { name: "secret", device_type: DiscreteGpu, backend: Vulkan }')
            bundle = command[command.index("--project") - 1]
            bundle.write_text("secret")
            Path(str(bundle) + ".licenses.txt").write_text("secret")
            return 0, 20

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            private, public = root / "private", root / "public"
            private.mkdir()
            public.mkdir()
            (root / "Avatars").mkdir()
            args = type("Args", (), dict(timeout=1, strict_shaders=False, preview_shaders=False, surface_shaders=False, trace_and_optimize=False,
                                         scan_only=False, include_sdk_avatars=False, keep_bundles=False, vulkan="gpu", avatars=root / "Avatars"))
            with patch.dict(api["batch"].__globals__, run=worker), contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(api["batch"](args, [root / "secret"], private, public), 1)
            summary = json.loads((public / "summary.json").read_text())
            self.assertEqual(summary["failures"], {"scan/other": 1, "ndmf/timeout": 1,
                                                   "ndmf/missing_playback_dependency": 1})
            self.assertEqual(summary["vulkan"], "gpu")
            self.assertEqual((summary["installed"], summary["install_failed"]), (1, 0))
            installed = next(args.avatars.glob("*.vrca"))
            self.assertEqual(installed.read_text(), "secret")
            self.assertTrue(Path(str(installed) + ".licenses.txt").is_file())
            self.assertEqual(json.loads((private / "results.jsonl").read_text().splitlines()[-1])["installed_path"],
                             str(installed))
            last = json.loads((public / "results.jsonl").read_text().splitlines()[-1])
            self.assertEqual(last["adapter"], dict(device="DiscreteGpu", backend="Vulkan"))
            self.assertEqual(summary["success_ms"]["median"], 20)
            self.assertEqual(summary["without_avatar"], 1)
            self.assertEqual(summary["build_ms"], 1049)
            self.assertEqual(summary["recovered_with_preview"], 1)
            self.assertTrue(last["preview_shaders"])
            self.assertEqual(last["strict_attempt"]["ms"], 14)
            self.assertIn("Unsupported avatar shader", (public / last["strict_attempt"]["diagnostic_log"]).read_text())
            self.assertFalse(list(private.rglob("*.vrca*")))
            self.assertIn("secret", (private / "results.jsonl").read_text())
            rows = [json.loads(line) for line in (public / "results.jsonl").read_text().splitlines()]
            self.assertEqual(len(rows), 5)
            for row in rows:
                log = (public / row["diagnostic_log"]).read_text()
                if row["kind"] == "asset":
                    self.assertEqual(log, "Broken <path>: <vrc-id>")
                elif row["status"] != "ok" or row["kind"] == "scan":
                    self.assertIn("[NDMF] Warning (Root/Body)", log)
                    self.assertIn("0123456789abcdef0123456789abcdef in Source.cs:line 42", log)
            self.assertIn("avtr_secret", (private / "P0001/scan.log").read_text())
            for item in public.rglob("*"):
                if item.is_dir():
                    continue
                self.assertNotIn("secret", item.read_text())
                self.assertNotIn(tmp, item.read_text())

            args.include_sdk_avatars = True
            args.strict_shaders = True
            (root / "strict-private").mkdir()
            (root / "strict-public").mkdir()
            with patch.dict(api["batch"].__globals__, run=worker), contextlib.redirect_stdout(io.StringIO()):
                api["batch"](args, [root / "secret"], root / "strict-private", root / "strict-public")
            strict = json.loads((root / "strict-public/summary.json").read_text())
            self.assertTrue(strict["include_sdk_avatars"])
            self.assertEqual(strict["shader_retries"], 0)
            self.assertEqual(strict["failures"]["materials/unsupported_shader"], 1)

            args.strict_shaders = False
            args.surface_shaders = True
            (root / "surface-private").mkdir()
            (root / "surface-public").mkdir()
            with patch.dict(api["batch"].__globals__, run=worker), contextlib.redirect_stdout(io.StringIO()):
                api["batch"](args, [root / "secret"], root / "surface-private", root / "surface-public")
            surface = json.loads((root / "surface-public/summary.json").read_text())
            self.assertEqual(surface["flags"], ["--preview-shaders", "--surface-shaders"])
            self.assertEqual(surface["shader_retries"], 0)

            self.assertEqual(len(list(args.avatars.glob("*.vrca"))), 2)
            args.avatars = installed  # a file cannot serve as the destination
            (root / "bad-private").mkdir()
            (root / "bad-public").mkdir()
            with patch.dict(api["batch"].__globals__, run=worker), contextlib.redirect_stdout(io.StringIO()):
                api["batch"](args, [root / "secret"], root / "bad-private", root / "bad-public")
            bad = json.loads((root / "bad-public/summary.json").read_text())
            self.assertEqual((bad["succeeded"], bad["installed"], bad["install_failed"]), (1, 0, 1))
            self.assertEqual(len(list((root / "bad-private").rglob("*.vrca*"))), 2)

    def test_dangling_avatar_link(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "project/Assets").mkdir(parents=True)
            link = root / "Avatars"
            link.symlink_to(root / "missing", target_is_directory=True)
            with patch.dict(os.environ, MOFURUN_AVATARS=str(link)), patch.dict(api["main"].__globals__, CLI=Path(sys.executable)), \
                    patch.object(sys, "argv", ["batch", str(root / "project"), str(root / "report")]), \
                    contextlib.redirect_stderr(io.StringIO()) as errors, self.assertRaises(SystemExit) as error:
                api["main"]()
            self.assertEqual(error.exception.code, 2)
            self.assertIn("Avatars directory unavailable", errors.getvalue())
            self.assertFalse((root / "report").exists())
            with self.assertRaises(FileNotFoundError):
                api["install_avatar"](link, "case", "test", root / "source", root / "licenses")
            self.assertFalse((root / "missing").exists())

    def test_install_collision(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            bundle, notices = root / "source", root / "credits"
            bundle.write_text("new")
            notices.write_text("notice")
            previous = root / "MFR-case Face.vrca"
            previous.write_text("old")
            installed = api["install_avatar"](root, "case", "Face", bundle, notices)
            self.assertEqual(installed.name, "MFR-case Face (2).vrca")
            self.assertEqual(previous.read_text(), "old")
            self.assertFalse(Path(str(previous) + ".licenses.txt").exists())
            safe = api["install_avatar"](root, "case", "../bad:/名前" * 80, bundle, notices)
            self.assertEqual(safe.parent, root)
            self.assertNotIn(":", safe.name)
            self.assertFalse(list(root.glob(".mofurun-*")))

    def test_projection_diagnostics(self):
        self.assertEqual(api["reason"](1, "InvalidDataException: Unsupported playback script on AvatarBehaviour.1"),
                         "unsupported_playback_script")
        self.assertEqual(api["reason"](1, "InvalidDataException: Animator requires an embedded controller"),
                         "unembedded_controller")

    def test_redaction(self):
        redact = api["redact"]
        for path in ("/home/secret/file", "/tmp/with spaces/secret", r"C:\secret\file",
                     r"\\server\share\secret", "file:///secret/file"):
            self.assertEqual(redact(f"Missing '{path}' (error)"), "Missing '<path>' (error)")
        self.assertEqual(redact("   at Tool.Run() in /source/Check.cs:line 32"),
                         "   at Tool.Run() in Check.cs:line 32")
        self.assertEqual(redact("NDMF / Optimize Root/Body"), "NDMF / Optimize Root/Body")
        self.assertEqual(redact("https://host/AVTR_1234-abcd?user=usr_secret"),
                         "https://host/<vrc-id>?user=<vrc-id>")
        self.assertEqual(redact("wrld_example avtr_abc-def usr_123"), "<vrc-id> <vrc-id> <vrc-id>")

    def test_missing_lavapipe(self):
        with tempfile.TemporaryDirectory() as tmp, patch.dict(os.environ, {"LAVAPIPE_ICD": tmp + "/missing"}):
            with self.assertRaisesRegex(ValueError, "Install Mesa Lavapipe"):
                api["check_lavapipe"]()
            self.assertEqual(api["reason"](1, "InvalidOperationException: No Vulkan device. Install Mesa Lavapipe"),
                             "vulkan_unavailable")
            self.assertEqual(api["reason"](1, "TexTransTool requires TTCE-Wgpu."), "ttce_unavailable")

    def test_timeout(self):
        with tempfile.TemporaryDirectory() as tmp:
            code, _ = api["run"]([sys.executable, "-c", "import time; time.sleep(5)"],
                                 Path(tmp) / "timeout.log", .1)
            self.assertIsNone(code)


if __name__ == "__main__":
    unittest.main()
