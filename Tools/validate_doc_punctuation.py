"""Reject prose semicolons on newly edited lines of project Markdown."""
import re
import subprocess
import sys

VENDOR = ("Assets/Packages/", "Assets/Spine/", "Assets/Spine Examples/", "Assets/Layer Lab/")
INLINE = re.compile(r"(`+)(?!`).*?\1(?!`)|\]\([^)]*\)|&(?:#\d+|#x[0-9a-fA-F]+|\w+);")


def prose_lines(lines):
    fence = None
    for number, line in enumerate(lines, 1):
        marker = re.match(r"^ {0,3}(`{3,}|~{3,})(.*)$", line)
        if marker:
            delimiter, tail = marker.groups()
            if fence is None:
                fence = delimiter
            elif delimiter.startswith(fence) and not tail.strip():
                fence = None
            continue
        if fence is None and not line.startswith(("    ", "\t")) and re.search("[;；]", INLINE.sub("", line)):
            yield number


def git(*args):
    return subprocess.check_output(["git", *args])


def check(base, head):
    names = git("diff", "--name-only", "--diff-filter=AMR", "-z", base, head, "--", "*.md")
    errors = []
    for raw in names.split(b"\0"):
        if not raw:
            continue
        path = raw.decode()
        if path.startswith(VENDOR):
            continue
        patch = git("diff", "--no-color", "--no-ext-diff", "--unified=0", base, head, "--", path)
        edited = set()
        for start, count in re.findall(rb"^@@ -[\d,]+ \+(\d+)(?:,(\d+))? @@", patch, re.M):
            edited.update(range(int(start), int(start) + int(count or 1)))
        lines = git("show", head + ":" + path).decode("utf-8-sig", errors="replace").splitlines()
        for number in sorted(edited.intersection(prose_lines(lines))):
            errors.append(f"{path}:{number}: split prose at the semicolon")
    return errors


if __name__ == "__main__":
    errors = check(*sys.argv[1:])
    for error in errors:
        print(error)
    sys.exit(bool(errors))
