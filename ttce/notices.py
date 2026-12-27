"""Collect notices from the target-filtered, locked Cargo dependency graph."""
import json
from pathlib import Path
import sys

texts = {}
for package in json.load(sys.stdin)["packages"]:
    name = package["name"]
    print(name, package["version"], package["license"], package.get("repository") or "")
    directory = Path(package["manifest_path"]).parent
    for file in sorted(directory.iterdir()):
        if file.is_file() and file.name.lower().startswith(("license", "copying", "notice", "copyright")):
            texts.setdefault(file.read_text().strip(), []).append(name)
for text, names in texts.items():
    print("\n---", ", ".join(names), "---\n")
    print(text)
