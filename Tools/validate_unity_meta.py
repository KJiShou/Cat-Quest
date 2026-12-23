"""Check Unity asset identity across two committed Git trees."""
import argparse
import re
import subprocess
from collections import Counter
from pathlib import PurePosixPath

GUID = re.compile(rb"(?m)^guid: ([0-9a-f]{32})\r?$")


def git(*args, check=True):
    return subprocess.run(["git", *args], capture_output=True, check=check)


def paths(rev):
    return {p.decode() for p in git("ls-tree", "-rz", "--name-only", rev, "--", "Assets").stdout.split(b"\0") if p}


def importable(path):
    return not any(part.startswith((".", "~")) or part.endswith("~") or part.lower() == "cvs"
                   for part in path.split("/")) and not path.lower().endswith((".tmp", ".meta"))


def check(base, head):
    changes = git("diff", "--name-status", "-z", "-M", base, head, "--", "Assets").stdout.split(b"\0")
    if changes == [b""]:
        return []
    before, after = paths(base), paths(head)
    existing_dirs = {str(parent) for p in before for parent in PurePosixPath(p).parents}
    tokens = iter(s.decode() for s in changes if s)
    problems = []
    changed_meta = set()

    def guid(rev, path):
        matches = GUID.findall(git("show", rev + ":" + path).stdout)
        return matches[0] if len(matches) == 1 else None

    for status in tokens:
        old = next(tokens)
        path = next(tokens) if status.startswith("R") else old
        if path.endswith(".meta"):
            if old not in after and (old[:-5] in after or any(p.startswith(old[:-5] + "/") for p in after)):
                problems.append("Removed metadata from a retained asset: " + old)
            if path in after:
                changed_meta.add(path)
                if path in before and guid(base, path) != guid(head, path):
                    problems.append("Changed GUID: " + path)
            continue
        if not importable(path):
            continue
        if status.startswith(("R", "D")) and old not in after and old + ".meta" in after:
            problems.append("Asset removed without its metadata: " + old)
        # Unity imports a native macOS package as one asset. Its signed
        # Contents tree does not have per-file or per-directory sidecars.
        package = next((str(parent) for parent in PurePosixPath(path).parents
                        if parent.suffix.lower() == ".bundle"
                        and str(parent) + "/Contents/Info.plist" in after), None)
        if package or path in after:
            asset = package or path
            if asset + ".meta" not in after:
                problems.append("Missing metadata: " + asset)
            for parent in PurePosixPath(asset).parents:
                if str(parent) in (".", "Assets") or str(parent) in existing_dirs:
                    break
                if str(parent) + ".meta" not in after:
                    problems.append("Missing directory metadata: " + str(parent))
        if status.startswith("R") and old + ".meta" in before and path + ".meta" in after:
            if guid(base, old + ".meta") != guid(head, path + ".meta"):
                problems.append("Renamed asset lost its GUID: " + path)

    if changed_meta:
        # Restrict legacy findings to GUIDs touched by this change.
        output = git("grep", "-I", "-h", "-E", "^guid: [0-9a-f]{32}", head, "--", "Assets/*.meta", check=False)
        if output.returncode not in (0, 1):
            output.check_returncode()
        counts = Counter(GUID.findall(output.stdout))
        for path in sorted(changed_meta):
            value = guid(head, path)
            if not value or counts[value] != 1:
                problems.append("Missing, malformed or duplicate GUID: " + path)
            if path[:-5] not in after and b"folderAsset: yes" not in git("show", head + ":" + path).stdout.splitlines():
                problems.append("Metadata has no asset: " + path)
    return sorted(set(problems))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("base")
    parser.add_argument("head", nargs="?", default="HEAD")
    args = parser.parse_args()
    errors = check(args.base, args.head)
    if errors:
        parser.exit(1, "\n".join(errors) + "\n")
