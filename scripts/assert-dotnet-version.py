#!/usr/bin/env python3
"""Explorer stays on .NET 10 until .NET 12 (docs/decisions/dotnet-version.md): every target is net10.0, the
.NET-line packages stay off 11 and 12, and global.json pins SDK 10 without rolling to a later major.
Usage: assert-dotnet-version.py [root]. Exit 1 on a finding, 2 when it could not read what it checks."""
import json, os, re, subprocess, sys

NOTE = "docs/decisions/dotnet-version.md"
TFM, MAJOR, NEXT = "net10.0", 10, 12
# .github/dependabot.yml ignores the same families at [11, NEXT + 1); scripts/test-assert-dotnet-version.sh compares them.
LINE_PACKAGES = re.compile(r"^(Microsoft\.AspNetCore\.|Microsoft\.Extensions\.|Microsoft\.JSInterop(\.|$)|Microsoft\.Bcl\."
                           r"|Microsoft\.EntityFrameworkCore(\.|$)|Microsoft\.Data\.Sqlite(\.|$)|System\.)", re.I)
ATTRS = r"""((?:"[^"]*"|'[^']*'|[^>"'])*?)"""
TFM_ELEMENT = re.compile(r"<\s*TargetFrameworks?\b" + ATTRS + r">(.*?)<\s*/\s*TargetFrameworks?\s*>", re.I | re.S)
PACKAGE = re.compile(r"<\s*Package(?:Reference|Version)\b" + ATTRS + r"(?:/\s*>|>(.*?)<\s*/\s*Package(?:Reference|Version)\s*>)",
                     re.I | re.S)
COMMENT = re.compile(r"<!--.*?-->", re.S)
MAJOR_OF = re.compile(r"^[\s\[(]*(\d+)(?=[.,\])\s*-]|$)")
PRUNE = {"bin", "obj", "node_modules", ".git", ".worktrees", "artifacts"}


def attr(attrs, name):
    m = re.search(rf"\b{name}\s*=\s*([\"'])(.*?)\1", attrs, re.I | re.S)
    return m.group(2).strip() if m else None


def why(major):
    reason = ".NET 11 is skipped on purpose" if major == 11 else f"only .NET {MAJOR} is allowed"
    return f"{reason}: see {NOTE}"


def tfm_major(tfm):
    m = re.match(r"net(\d+)", tfm, re.I)
    return int(m.group(1)) if m else None


def unreadable(what, error):
    where = f" file={what}" if what else ""
    print(f"::error{where}::{what or 'the repository root'} could not be read ({type(error).__name__}): the check stopped")
    return 2


def main():
    try:
        root = sys.argv[1] if len(sys.argv) > 1 else subprocess.check_output(
            ["git", "rev-parse", "--show-toplevel"], text=True).strip()
    except (OSError, subprocess.CalledProcessError) as e:
        return unreadable("", e)
    errors, targets, walk_errors = [], 0, []
    for folder, dirs, files in os.walk(root, onerror=walk_errors.append):
        dirs[:] = [d for d in dirs if d not in PRUNE]
        for name in files:
            if not name.lower().endswith((".csproj", ".props", ".targets")):
                continue
            path = os.path.join(folder, name)
            rel = os.path.relpath(path, root)
            try:
                text = COMMENT.sub("", open(path, encoding="utf-8-sig").read())
            except (OSError, UnicodeError) as e:
                return unreadable(rel, e)
            for _, value in TFM_ELEMENT.findall(text):
                targets += 1
                tfms = [t.strip() for t in value.split(";") if t.strip()]
                if not tfms:
                    errors.append((rel, f"an empty TargetFramework, expected {TFM}. {why(None)}"))
                for tfm in tfms:
                    if tfm.lower() != TFM and not tfm.lower().startswith(TFM + "-"):
                        errors.append((rel, f"targets {tfm}, expected {TFM}. {why(tfm_major(tfm))}"))
            for attrs, body in PACKAGE.findall(text):
                package = attr(attrs, "Include") or attr(attrs, "Update") or ""
                version = attr(attrs, "Version")
                if version is None and body:
                    m = re.search(r"<\s*Version\b[^>]*>\s*([^<]*?)\s*<", body, re.I)
                    version = m.group(1) if m else None
                if not LINE_PACKAGES.match(package) or not version:
                    continue
                m = MAJOR_OF.match(version)
                if m and MAJOR < int(m.group(1)) <= NEXT:
                    errors.append((rel, f"{package} {version}, expected major {MAJOR}. {why(int(m.group(1)))}"))
    if walk_errors:
        return unreadable(os.path.relpath(walk_errors[0].filename, root), walk_errors[0])
    if targets == 0:
        print(f"::error::no TargetFramework found under {root}: the check read nothing")
        return 2
    try:
        sdk = json.load(open(os.path.join(root, "global.json"), encoding="utf-8-sig"))["sdk"]
        version = sdk["version"]
        sdk_major = int(version.split(".")[0])
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as e:
        print(f"::error file=global.json::no sdk.version read ({type(e).__name__}): the check read nothing")
        return 2
    if sdk_major != MAJOR:
        errors.append(("global.json", f"SDK {version}, expected {MAJOR}.x. {why(sdk_major)}"))
    if str(sdk.get("rollForward", "")).lower() in ("latestmajor", "major"):
        errors.append(("global.json", f"rollForward {sdk['rollForward']} can build on a later SDK major. {why(None)}"))
    for rel, message in errors:
        print(f"::error file={rel}::{message}")
    if errors:
        return 1
    print(f"dotnet version: {targets} TargetFramework element(s) are {TFM}, no .NET-line package is at 11 or 12, "
          f"global.json's SDK is {version}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
