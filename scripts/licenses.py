"""Inspect restored packages. No external requests or execution of package code."""
import json
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def allowed(name, license_id):
    package = name.lower()
    if license_id == "MIT":
        return True
    if package == "nettopologysuite":
        return license_id == "BSD-3-Clause"
    if package in {"pdfpig", "xunit", "xunit.runner.visualstudio"}:
        return license_id == "Apache-2.0"
    return package == "sqlitepclraw.lib.e_sqlite3" and license_id == "Public Domain"


def license_of(path):
    spec = next(path.glob("*.nuspec"))
    tag = ET.parse(spec).find(".//{*}license")
    if tag is None:
        return "UNKNOWN"
    if tag.get("type") == "expression":
        return tag.text.strip()
    if tag.text == "LICENSE.txt" and (path / tag.text).read_text(encoding="utf-8-sig").strip() == (
        "SQLite is Public Domain\n\nhttps://sqlite.org/copyright.html"
    ):
        return "Public Domain"
    return "file: " + tag.text


def scan(project):
    assets = json.loads((project.parent / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    direct = {n.lower() for f in assets["project"]["frameworks"].values()
              for n in f.get("dependencies", {})}
    seen = set()
    for package, lib in assets["libraries"].items():
        if lib["type"] != "package":
            continue
        name, version = package.split("/")
        folder = next(Path(d) / lib["path"] for d in assets["packageFolders"]
                      if (Path(d) / lib["path"]).is_dir())
        license_id = license_of(folder)
        is_direct = name.lower() in direct
        if is_direct and not allowed(name, license_id):
            raise ValueError(f"{project.name}: {package} ({license_id})")
        seen.add(name.lower())
        yield name, version, license_id, is_direct
    if direct - seen:
        raise ValueError(f"Unresolved packages: {direct - seen}")


def main():
    packages = {}
    for folder in ("src", "tests", "rag", "tools"):
        for project in sorted((ROOT / folder).rglob("*.csproj")):
            for name, version, license_id, direct in scan(project):
                key = (name, version, license_id)
                packages[key] = direct or packages.get(key, False)
    if not packages:
        raise ValueError("Restore the solution first")
    rows = ["# NuGet", "", "| Package | Version | License | Direct |", "|---|---|---|---|"]
    for key, direct in sorted(packages.items()):
        rows.append("| " + " | ".join(key) + (" | yes |" if direct else " | no |"))
    (ROOT / "docs/packages.md").write_text("\n".join(rows)+"\n", encoding="utf-8", newline="\n")
    print(f"Checked {len(packages)} packages")


if __name__ == "__main__":
    main()
