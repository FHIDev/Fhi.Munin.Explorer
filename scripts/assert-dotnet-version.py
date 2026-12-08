#!/usr/bin/env python3
"""Explorer stays on .NET 10 until .NET 12 (docs/decisions/dotnet-version.md): every target is net10.0, the
.NET-line packages stay on major 10, and global.json pins SDK 10 without rolling to a later major.
Usage: assert-dotnet-version.py [root]. Exit 1 on a finding, 2 when it could not read what it checks."""
import json, os, re, subprocess, sys

NOTE = "docs/decisions/dotnet-version.md"
TFM, MAJOR = "net10.0", 10
LINE_PACKAGES = re.compile(r"^(Microsoft\.AspNetCore\.|Microsoft\.Extensions\.|System\.)", re.I)
TFM_ELEMENT = re.compile(r"<\s*TargetFrameworks?\b[^>]*>(.*?)<\s*/\s*TargetFrameworks?\s*>", re.I | re.S)
PACKAGE = re.compile(r"<\s*Package(?:Reference|Version)\b([^>]*?)(/?)>(?:(.*?)<\s*/\s*Package(?:Reference|Version)\s*>)?",
                     re.I | re.S)
PRUNE = {"bin", "obj", "node_modules", ".git", ".worktrees", "artifacts"}


def attr(attrs, name):
    m = re.search(rf'\b{name}\s*=\s*"([^"]*)"', attrs, re.I)
    return m.group(1) if m else None


def why(found):
    reason = ".NET 11 is skipped on purpose" if found.startswith(("net11", "11")) else f"only .NET {MAJOR} is allowed"
    return f"{reason}: see {NOTE}"


def main():
    root = sys.argv[1] if len(sys.argv) > 1 else subprocess.check_output(
        ["git", "rev-parse", "--show-toplevel"], text=True).strip()
    errors, targets = [], 0
    for folder, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in PRUNE]
        for name in files:
            if not name.lower().endswith((".csproj", ".props", ".targets")):
                continue
            path = os.path.join(folder, name)
            rel = os.path.relpath(path, root)
            text = open(path, encoding="utf-8-sig").read()
            for value in TFM_ELEMENT.findall(text):
                targets += 1
                tfms = [t.strip() for t in value.split(";") if t.strip()]
                if not tfms:
                    errors.append((rel, f"an empty TargetFramework, expected {TFM}. {why('')}"))
                for tfm in tfms:
                    if tfm.lower() != TFM and not tfm.lower().startswith(TFM + "-"):
                        errors.append((rel, f"targets {tfm}, expected {TFM}. {why(tfm.lower())}"))
            for attrs, _, body in PACKAGE.findall(text):
                package = attr(attrs, "Include") or attr(attrs, "Update") or ""
                version = attr(attrs, "Version")
                if version is None and body:
                    m = re.search(r"<\s*Version\s*>\s*([^<]*?)\s*<", body, re.I)
                    version = m.group(1) if m else None
                if not LINE_PACKAGES.match(package) or not version:
                    continue
                m = re.match(r"\s*[\[(]?\s*(\d+)\.", version)
                if m and int(m.group(1)) > MAJOR:
                    errors.append((rel, f"{package} {version}, expected major {MAJOR}. {why(version)}"))
    if targets == 0:
        print(f"::error::no TargetFramework found under {root}: the check read nothing")
        return 2
    try:
        sdk = json.load(open(os.path.join(root, "global.json"), encoding="utf-8-sig"))["sdk"]
        version = sdk["version"]
    except (OSError, ValueError, KeyError, TypeError) as e:
        print(f"::error file=global.json::no sdk.version read ({type(e).__name__}): the check read nothing")
        return 2
    if version.split(".")[0] != str(MAJOR):
        errors.append(("global.json", f"SDK {version}, expected {MAJOR}.x. {why(version)}"))
    if str(sdk.get("rollForward", "")).lower() in ("latestmajor", "major"):
        errors.append(("global.json", f"rollForward {sdk['rollForward']} can build on a later SDK major. {why('')}"))
    for rel, message in errors:
        print(f"::error file={rel}::{message}")
    if errors:
        return 1
    print(f"dotnet version: {targets} TargetFramework element(s) are {TFM}, .NET-line packages are {MAJOR}.x, "
          f"global.json's SDK is {version}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
