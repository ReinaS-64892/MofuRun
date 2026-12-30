#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Exercise report boundaries without Unity assets or a shader toolchain."""
import contextlib
import io
import json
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
            log.write_text("secret avatar, avtr_secret, Missing playback dependency secret")
            if command[1] == "--scan-local-test":
                with command[3].open("w") as inventory:
                    for error, avatars in (("secret", []), (None, []), (None, [
                            dict(Name="secret", Id=str(i)) for i in range(3)])):
                        api["emit"](inventory, dict(Path="/secret/secret.unity", Error=error, Avatars=avatars))
                return 0, 10
            command[-1].write_text("import 1\nndmf 6\nend 12\n")
            if command[-3] == "0":
                return 1, 15
            if command[-3] == "1":
                return None, 1000
            command[3].write_text("secret")
            Path(str(command[3]) + ".licenses.txt").write_text("secret")
            return 0, 20

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            private, public = root / "private", root / "public"
            private.mkdir()
            public.mkdir()
            args = type("Args", (), dict(timeout=1, preview_shaders=False, trace_and_optimize=False,
                                         scan_only=False, keep_bundles=False))
            with patch.dict(api["batch"].__globals__, run=worker), contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(api["batch"](args, [root / "secret"], private, public), 1)
            summary = json.loads((public / "summary.json").read_text())
            self.assertEqual(summary["failures"], {"scan/other": 1, "ndmf/timeout": 1,
                                                   "ndmf/missing_playback_dependency": 1})
            self.assertEqual(summary["success_ms"]["median"], 20)
            self.assertEqual(summary["without_avatar"], 1)
            self.assertEqual(summary["build_ms"], 1035)
            self.assertFalse(list(private.rglob("*.vrca*")))
            self.assertIn("secret", (private / "results.jsonl").read_text())
            for item in public.iterdir():
                self.assertNotIn("secret", item.read_text())
                self.assertNotIn(tmp, item.read_text())

    def test_timeout(self):
        with tempfile.TemporaryDirectory() as tmp:
            code, _ = api["run"]([sys.executable, "-c", "import time; time.sleep(5)"],
                                 Path(tmp) / "timeout.log", .1)
            self.assertIsNone(code)


if __name__ == "__main__":
    unittest.main()
