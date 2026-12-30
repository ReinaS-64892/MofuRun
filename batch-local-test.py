#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Run isolated MofuRun Local Tests and emit a shareable coverage report."""
import argparse
from collections import Counter
import itertools
import json
import math
import os
from pathlib import Path
import re
import resource
import shutil
import signal
import statistics
import subprocess
import tempfile
import time

ROOT = Path(__file__).resolve().parent
CLI = ROOT / "src/cli/bin/Release/net11.0/MofuRun"
STAGES = ("import", "ndmf", "materials", "write")


def avatars_directory():
    """Use the same Local Test location as the Unity editor integration."""
    custom = os.getenv("MOFURUN_AVATARS")
    if custom:
        if not Path(custom).is_absolute():
            raise ValueError("MOFURUN_AVATARS must be absolute.")
        return Path(custom)
    suffix = Path("AppData/LocalLow/VRChat/VRChat/Avatars")
    if os.getenv("WINEPREFIX"):
        import pwd
        wine = Path(os.environ["WINEPREFIX"]) / "drive_c/users" / pwd.getpwuid(os.getuid()).pw_name / suffix
        if wine.is_dir() or wine.is_symlink():
            return wine
    steam = Path.home() / ".local/share/Steam"
    for root in (steam, Path.home() / ".steam/steam", Path.home() / ".var/app/com.valvesoftware.Steam/data/Steam"):
        prefix = root / "steamapps/compatdata/438100/pfx"
        if prefix.is_dir():
            return prefix / "drive_c/users/steamuser" / suffix
    return steam / "steamapps/compatdata/438100/pfx/drive_c/users/steamuser" / suffix


def install_avatar(destination, case, name, bundle, notices):
    # Stage on the target filesystem. Publish the complete bundle last and
    # never overwrite another process's files, even on concurrent runs.
    label = re.sub(r'[<>:"/\\|?*\x00-\x1f\x7f]', "_", name).strip(" .")[:40]
    stem = f"MFR-{case} {label or 'Avatar'}"
    with tempfile.TemporaryDirectory(prefix=".mofurun-", dir=destination) as tmp:
        staged, credits = Path(tmp) / "bundle", Path(tmp) / "credits"
        shutil.copyfile(bundle, staged)
        shutil.copyfile(notices, credits)
        for number in itertools.count(1):
            suffix = "" if number == 1 else f" ({number})"
            output = destination / (stem + suffix + ".vrca")
            text = output.with_suffix(".vrca.licenses.txt")
            try:
                os.link(credits, text)
            except FileExistsError:
                continue
            try:
                os.link(staged, output)
            except BaseException as error:
                if text.samefile(credits):
                    text.unlink()
                if isinstance(error, FileExistsError):
                    continue
                raise
            return output


def check_lavapipe():
    probe = subprocess.run([ROOT / "with-lavapipe.sh", "true"], capture_output=True)
    if probe.returncode:
        raise ValueError(probe.stderr.decode(errors="replace").strip())


def adapter(log):
    # Export only known enum values from the TTCE-Wgpu diagnostic.
    with log.open(errors="replace") as lines:
        for line in lines:
            if line.strip() != "[TTCE-Wgpu] Adapter :":
                continue
            info = next(lines, "")
            device = re.search(r"device_type: (DiscreteGpu|IntegratedGpu|VirtualGpu|Cpu|Other),", info)
            backend = re.search(r"backend: (Vulkan|Gl|Metal|Dx12) ", info)
            return dict(device=device[1] if device else "unknown", backend=backend[1] if backend else "unknown")
    return None


def elapsed(start):
    return round((time.monotonic() - start) * 1000)


def run(command, log, timeout):
    start = time.monotonic()
    with log.open("xb") as output:
        with subprocess.Popen(command, stdout=output, stderr=subprocess.STDOUT,
                              start_new_session=True, cwd=ROOT) as process:
            try:
                code = process.wait(timeout=timeout)
            except (subprocess.TimeoutExpired, KeyboardInterrupt) as ex:
                os.killpg(process.pid, signal.SIGKILL)
                process.wait()
                if isinstance(ex, KeyboardInterrupt):
                    raise
                code = None
    return code, elapsed(start)


def reason(code, diagnostic):
    # Keep the summary categories stable even when diagnostic details vary.
    if code is None:
        return "timeout"
    if code < 0:
        return "signal"
    for token, category in (
        ("No Vulkan device.", "vulkan_unavailable"),
        ("TexTransTool requires TTCE-Wgpu", "ttce_unavailable"),
        ("Install Mesa Lavapipe (vulkan-swrast", "lavapipe_unavailable"),
        ("Duplicate asset GUID", "duplicate_guid"),
        ("Missing prefab dependency", "missing_prefab"),
        ("Circular or excessively deep", "prefab_cycle_or_depth"),
        ("requires a Humanoid", "missing_humanoid"),
        ("requires a compiled Humanoid", "missing_rig"),
        ("requires at least one material", "missing_material"),
        ("Unsupported avatar shader", "unsupported_shader"),
        ("Animator requires an embedded controller", "unembedded_controller"),
        ("Missing playback dependency", "missing_playback_dependency"),
        ("Missing menu icon", "missing_menu_icon"),
        ("Unresolved source object", "unresolved_prefab_object"),
        ("Missing component addition", "missing_component_addition"),
        ("Expected a sequence", "expected_sequence"),
        ("Missing prefab parent", "missing_prefab_parent"),
        ("Native vkd3d build failed", "compiler_setup"),
        ("Native vkd3d failed", "shader_compiler"),
        ("Unsupported playback script", "unsupported_playback_script"),
        ("Unsupported script", "unsupported_script"),
        ("FileNotFoundException", "missing_file"),
        ("DllNotFoundException", "missing_library"),
        ("NotSupportedException", "unsupported"),
        ("InvalidDataException", "invalid_data"),
        ("NullReferenceException", "null_reference"),
        ("ArgumentException", "argument"),
        ("InvalidOperationException", "invalid_operation"),
        ("IOException", "io"),
    ):
        if token in diagnostic:
            return category
    return "other"


def stages(path):
    marks = []
    if path.exists():
        for line in path.read_text().splitlines():
            parts = line.split()
            if len(parts) == 2 and parts[0] in (*STAGES, "end") and parts[1].isdigit():
                marks.append((parts[0], int(parts[1])))
    times = {a: y - x for (a, x), (_, y) in zip(marks, marks[1:])}
    return times, next((stage for stage, _ in reversed(marks) if stage in STAGES), "startup")


def emit(file, row):
    print(json.dumps(row, ensure_ascii=True), file=file, flush=True)


# Keep relative Unity object paths and asset GUIDs. Absolute paths can contain
# spaces, so prefer over-redacting the rest of an unquoted path to leaking it.
VRC_ID = re.compile(r"(?i)(?:usr|avtr|wrld|grp|file|inst|prnt|prop|authcookie|twofactorcookie)_[a-z0-9_-]+")
ABSOLUTE = r"""(?:file:/+|(?<!\w)[a-zA-Z]:[\\/]|\\\\|(?<![\w./])/(?![\s/]))"""
SOURCE = re.compile(r"""\bin """ + ABSOLUTE + r"""[^\r\n]*?[\\/]([^\\/\r\n:]+\.cs):line (\d+)""")
PATH = re.compile(ABSOLUTE + r"""[^\r\n"<>|]*?(?=:line \d+|:\s|['"](?:[\s,;.)]|$)|["<>|\r\n]|$)""")


def redact(line):
    if line.lstrip().startswith("AdapterInfo {"):
        return "[adapter details omitted]\n"
    line = SOURCE.sub(r"in \1:line \2", line)
    line = PATH.sub("<path>", line)
    return VRC_ID.sub("<vrc-id>", line)


def share_log(public, row, source, error=None, suffix=""):
    # Only generated IDs can name a file.
    key = row.get("case") or row.get("asset") or row["project"]
    if not re.fullmatch(r"P[0-9]+(?:-F[0-9]+(?:-A[0-9]+)?)?", key):
        raise ValueError("Invalid report ID")
    name = f"logs/{key}{suffix}.log"
    (public / "logs").mkdir(exist_ok=True)
    with (public / name).open("x", encoding="utf-8") as output:
        if error is not None:
            output.writelines(map(redact, error.splitlines(keepends=True)))
        else:
            with source.open(encoding="utf-8", errors="replace") as lines:
                output.writelines(map(redact, lines))
    return dict(row, diagnostic_log=name)


def build(args, folder, project, path, avatar, case, base, flags, suffix=""):
    bundle = folder / (case + ".vrca")
    notices = Path(str(bundle) + ".licenses.txt")
    timing = folder / (case + suffix + ".timings")
    log = folder / (case + suffix + ".log")
    command = [CLI, path, bundle,
               "--project", project, "--local-test", "--local-test-root",
               avatar["Id"], "--timings", timing, *flags]
    if args.vulkan == "lavapipe":
        command[:0] = ["env", "MFR_PREFER_GPU=0", ROOT / "with-lavapipe.sh"]
    else:
        command[:0] = ["env", "WGPU_BACKEND=vulkan", "MFR_PREFER_GPU=1"]
    command.insert(1, "ULAC_LOCAL_LZMA=fast")
    code, ms = run(command, log, args.timeout)
    times, last = stages(timing)
    ok = code == 0 and all(p.is_file() and p.stat().st_size for p in (bundle, notices))
    row = dict(base, kind="build", case=case, ms=ms, stages_ms=times,
               status="ok" if ok else "failed")
    row["adapter"] = adapter(log)
    diagnostic = log.read_text(errors="replace")
    row["missing_controllers"] = diagnostic.count("Avatar preview resolved missing Animator controller ")
    row["preview_shaders"] = "--preview-shaders" in flags
    if not ok:
        category = reason(code, diagnostic) if code != 0 else "missing_output"
        row.update(stage=last, reason=category)

    detail = dict(row, path=path, avatar=avatar, exit_code=code, log=str(log), command=list(map(str, command)))
    if ok and args.avatars is not None:
        start = time.monotonic()
        try:
            installed = install_avatar(args.avatars, case, avatar["Name"], bundle, notices)
            detail["installed_path"] = str(installed)
            row["installed"] = True
        except OSError as error:
            # The build itself succeeded. Retain the pair for recovery and
            # continue measuring the remaining candidates.
            row["installed"] = False
            detail.update(install_error=str(error), retained_path=str(bundle))
            print(case, "Local Test install failed, retained private bundle", flush=True)
        row["install_ms"] = elapsed(start)
        detail.update(row)
    if not args.keep_bundles and row.get("installed") is not False:
        bundle.unlink(missing_ok=True)
        notices.unlink(missing_ok=True)
    return row, detail


def batch(args, projects, private, public):
    start = time.monotonic()
    failures = Counter()
    builds = []
    scan_errors = assets = empty = scan_ms = candidates = 0
    flags = [flag for flag, enabled in (("--preview-shaders", args.preview_shaders or args.surface_shaders),
                                        ("--surface-shaders", args.surface_shaders),
                                        ("--trace-and-optimize", args.trace_and_optimize)) if enabled]
    with (private / "results.jsonl").open("x") as details, (public / "results.jsonl").open("x") as results:
        for number, project in enumerate(projects, 1):
            pid = f"P{number:04d}"
            folder = private / pid
            folder.mkdir()
            inventory = folder / "inventory.jsonl"
            log = folder / "scan.log"
            print(f"{pid} scanning ({number}/{len(projects)})", flush=True)
            scan = [CLI, "--scan-local-test", project, inventory]
            if args.include_sdk_avatars:
                scan.append("--include-sdk-avatars")
            code, ms = run(scan, log, args.timeout)
            scan_ms += ms
            row = dict(project=pid, kind="scan", ms=ms, status="failed" if code != 0 else "ok")
            if code != 0:
                row["reason"] = reason(code, log.read_text(errors="replace"))
                scan_errors += 1
                failures["scan/" + row["reason"]] += 1
            emit(results, share_log(public, row, log))
            emit(details, dict(row, directory=str(project), exit_code=code))
            if not inventory.exists():
                continue
            with inventory.open() as lines:
                for index, line in enumerate(lines, 1):
                    try:
                        asset = json.loads(line)
                    except json.JSONDecodeError:
                        if code != 0:  # last record interrupted by a crash or timeout
                            break
                        raise
                    assets += 1
                    aid = f"{pid}-F{index:05d}"
                    kind = "scene" if asset["Path"].lower().endswith(".unity") else "prefab"
                    base = dict(project=pid, asset=aid, source=kind)
                    if asset["Error"]:
                        scan_errors += 1
                        category = reason(1, asset["Error"])
                        failures["scan/" + category] += 1
                        row = dict(base, kind="asset", status="failed", reason=category)
                        emit(results, share_log(public, row, None, asset["Error"]))
                        emit(details, dict(row, path=asset["Path"], error=asset["Error"]))
                    elif not asset["Avatars"]:
                        empty += 1
                    for instance, avatar in enumerate(asset["Avatars"], 1):
                        case = f"{aid}-A{instance:03d}"
                        candidates += 1
                        if args.scan_only:
                            row = dict(base, kind="candidate", case=case)
                            emit(results, row)
                            emit(details, dict(row, path=asset["Path"], avatar=avatar))
                            continue
                        row, detail = build(args, folder, project, asset["Path"], avatar, case, base, flags)
                        if (not args.strict_shaders and "--preview-shaders" not in flags and
                                row.get("reason") == "unsupported_shader" and row.get("stage") == "materials"):
                            # Keep both logs and timings. The fallback is a second
                            # isolated build of the same candidate, not another avatar.
                            strict = share_log(public, row, Path(detail["log"]), suffix="-strict")
                            strict_detail = detail
                            print(case, "retrying with --preview-shaders", flush=True)
                            row, detail = build(args, folder, project, asset["Path"], avatar, case, base,
                                                [*flags, "--preview-shaders"], suffix="-preview")
                            row["strict_attempt"] = strict
                            detail["strict_attempt"] = strict_detail
                        if row["status"] == "failed":
                            failures[row["stage"] + "/" + row["reason"]] += 1
                        if row.get("installed") is False:
                            failures["install/io"] += 1
                        builds.append(row)
                        emit(results, share_log(public, row, Path(detail["log"])))
                        emit(details, detail)
                        print(case, row["status"], row["ms"], "ms", row.get("reason", ""), flush=True)

    durations = sorted(b["ms"] for b in builds if b["status"] == "ok")
    retries = [b for b in builds if "strict_attempt" in b]
    summary = dict(projects=len(projects), assets=assets, without_avatar=empty, scan_errors=scan_errors,
                   candidates=candidates, scan_only=args.scan_only, builds=len(builds),
                   include_sdk_avatars=args.include_sdk_avatars,
                   succeeded=len(durations), failed=len(builds) - len(durations),
                   compression="lzma-fast", installed=sum(b.get("installed") is True for b in builds),
                   install_failed=sum(b.get("installed") is False for b in builds),
                   install_ms=sum(b.get("install_ms", 0) for b in builds),
                   shader_retries=len(retries), recovered_with_preview=sum(b["status"] == "ok" for b in retries),
                   strict_shaders=args.strict_shaders, elapsed_ms=elapsed(start), scan_ms=scan_ms,
                   build_ms=sum(b["ms"] for b in builds) + sum(b["strict_attempt"]["ms"] for b in retries),
                   failures=failures, flags=flags, timeout_seconds=args.timeout, vulkan=args.vulkan,
                   import_cache=os.getenv("MFR_IMPORT_CACHE") != "0",
                   shader_cache=os.getenv("ULAC_SHADER_CACHE") != "0")
    if durations:
        summary["success_ms"] = dict(median=statistics.median(durations),
                                     p95=durations[math.ceil(.95 * len(durations)) - 1], max=max(durations))
    report = json.dumps(summary, indent=2)
    (public / "summary.json").write_text(report + "\n")
    print(report)
    return int(bool(failures) or not candidates)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Unity project or directory containing Unity projects")
    parser.add_argument("output", type=Path, help="new report directory outside the projects")
    parser.add_argument("--timeout", type=int, default=1800, help="seconds per scan or build")
    parser.add_argument("--vulkan", choices=("gpu", "lavapipe"), default="gpu",
                        help="prefer the system GPU (default) or require Mesa Lavapipe for TexTransTool")
    parser.add_argument("--scan-only", action="store_true", help="inventory without building")
    parser.add_argument("--include-sdk-avatars", action="store_true", help="also scan VRChat SDK avatars and sample scenes")
    parser.add_argument("--keep-bundles", action="store_true")
    install = parser.add_mutually_exclusive_group()
    install.add_argument("--avatars", type=Path, help="VRChat Local Test Avatars directory (default: auto-detect)")
    install.add_argument("--no-install", action="store_true", help="benchmark without installing local avatars")
    shaders = parser.add_mutually_exclusive_group()
    shaders.add_argument("--preview-shaders", action="store_true", help="use preview shaders from the first attempt")
    shaders.add_argument("--surface-shaders", action="store_true",
                         help="compile supported shader sources from trusted projects, allowing preview fallback")
    shaders.add_argument("--strict-shaders", action="store_true", help="disable retry with preview shaders")
    parser.add_argument("--trace-and-optimize", action="store_true")
    args = parser.parse_args()
    os.umask(0o077)
    resource.setrlimit(resource.RLIMIT_CORE, (0, 0))
    os.environ["MOFURUN_DEBUG"] = "1"
    directory = args.directory.resolve()
    output = args.output.resolve()
    if not directory.is_dir() or args.timeout <= 0 or not CLI.is_file():
        parser.error("Check the input directory, positive timeout and Release CLI build.")
    projects = [directory] if (directory / "Assets").is_dir() else sorted(
        p for p in directory.iterdir() if not p.is_symlink() and (p / "Assets").is_dir())
    if not projects or any(p in output.parents for p in projects) or args.output.is_symlink() or output.exists():
        parser.error("Expected projects with Assets and a new output directory outside them.")
    if args.scan_only:
        args.vulkan = None
    elif args.vulkan == "lavapipe":
        if os.getenv("LAVAPIPE_ICD"):
            os.environ["LAVAPIPE_ICD"] = os.path.abspath(os.environ["LAVAPIPE_ICD"])
        try:
            check_lavapipe()
        except ValueError as error:
            parser.error(str(error))
    if args.scan_only or args.no_install:
        args.avatars = None
    else:
        try:
            args.avatars = (args.avatars or avatars_directory()).expanduser().absolute()
            target = args.avatars.resolve(strict=True)
            if not target.is_dir():
                raise NotADirectoryError(target)
        except (ValueError, OSError, RuntimeError) as error:
            parser.error(f"Local Test Avatars directory unavailable ({args.avatars}): {error}. "
                         "Specify an existing --avatars directory or use --no-install.")
        if any(target == p or p in target.parents for p in projects) or target == output or output in target.parents:
            parser.error("Choose an Avatars directory outside the projects and report.")
        print("Local Test Avatars:", args.avatars, flush=True)
    output.mkdir(parents=True)
    private, public = output / "private", output / "public"
    private.mkdir()
    public.mkdir()
    return batch(args, projects, private, public)


if __name__ == "__main__":
    raise SystemExit(main())
