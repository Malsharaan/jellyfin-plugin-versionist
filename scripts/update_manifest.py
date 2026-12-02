#!/usr/bin/env python3
"""Add (or replace) a version entry in the Jellyfin plugin repository manifest.

The manifest is a JSON array of packages, as expected by Jellyfin's
"Dashboard > Plugins > Repositories". Versions are kept newest first.
"""
import argparse
import json
import pathlib

PACKAGE = {
    "guid": "6b007dd7-12af-4341-9c2f-74f2d2e1c4f7",
    "name": "Versionist",
    "overview": "Movie editions next to their titles",
    "description": (
        "Shows the edition of each movie (Theatrical Cut, Director's Cut, Extended, Unrated...) "
        "next to its title: in colour in the web app and Jellyfin Media Player / Desktop, and as a "
        "title suffix in the other apps. Editions are detected from file names and can be set by "
        "the administrator on the movie's page. Labels are translated and colours configurable."
    ),
    "owner": "Malsharaan",
    "category": "General",
}


def version_key(v: str):
    return tuple(int(p) for p in v.split("."))


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--version", required=True)
    parser.add_argument("--target-abi", required=True)
    parser.add_argument("--source-url", required=True)
    parser.add_argument("--checksum", required=True)
    parser.add_argument("--timestamp", required=True)
    parser.add_argument("--changelog", default="")
    args = parser.parse_args()

    path = pathlib.Path(args.manifest)
    manifest = json.loads(path.read_text(encoding="utf-8")) if path.exists() else []

    package = next((p for p in manifest if p.get("guid") == PACKAGE["guid"]), None)
    if package is None:
        package = dict(PACKAGE, versions=[])
        manifest.append(package)
    else:
        package.update(PACKAGE)

    versions = [v for v in package.get("versions", []) if v.get("version") != args.version]
    versions.append({
        "version": args.version,
        "changelog": args.changelog,
        "targetAbi": args.target_abi,
        "sourceUrl": args.source_url,
        "checksum": args.checksum,
        "timestamp": args.timestamp,
    })
    versions.sort(key=lambda v: version_key(v["version"]), reverse=True)
    package["versions"] = versions

    path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
