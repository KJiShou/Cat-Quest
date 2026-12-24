"""Local, two-machine Cat Quest releases. See docs/desktop-release.zh-CN.md."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
from uuid import UUID
import zipfile

import github_api as gh
import macos
import sparkle

ROOT = Path(__file__).resolve().parents[2]
MANIFEST = "catquest-update.json"
PLATFORMS = ("win", "mac")
SUMS = "SHA256SUMS.txt"


def require(ok, message):
    if not ok:
        raise ValueError(message)


def numeric(version):
    require(
        re.fullmatch(r"(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){2}", version),
        "Expected a numeric major.minor.patch version",
    )
    parts = tuple(map(int, version.split(".")))
    require(max(parts) <= 2147483647, "Version exceeds Windows updater limits")
    return parts


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def local_file(path):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size > 0, f"Invalid file: {path}")
    return {"sha256": digest(path), "size": path.stat().st_size}


def remote_file(asset):
    value = asset.get("digest") or ""
    require(
        asset["state"] == "uploaded" and asset["size"] > 0 and re.fullmatch("sha256:[0-9a-f]{64}", value),
        f"Incomplete asset: {asset['name']}",
    )
    return {"sha256": value[7:], "size": asset["size"]}


def read_small(asset):
    require(asset["size"] <= 128000, "Unexpected metadata size")
    data = gh.download(asset)
    require(hashlib.sha256(data).hexdigest() == remote_file(asset)["sha256"], "Download checksum mismatch")
    return data


def record_name(platform):
    return f"build-{platform}.json"


def check_source(version, sha):
    require(gh.command("git", "rev-parse", "HEAD") == sha, "Check out the draft commit")
    # Unity 6000.3 adds trailing spaces to empty icon fields on macOS.
    # Do not rewrite the user's settings or ignore edits in other files.
    path = "ProjectSettings/ProjectSettings.asset"
    require(
        not gh.command(
            "git", "status", "--porcelain", "--untracked-files=normal", "--", ".", ":(exclude)" + path
        )
        and not gh.command("git", "diff", "--cached", "--name-only", "--", path)
        and not gh.command("git", "diff", "--ignore-space-at-eol", "HEAD", "--", path),
        "Build from a clean checkout. Commit or move pending changes first.",
    )
    settings = (ROOT / path).read_text(encoding="utf-8")
    require(
        re.search(r"^  bundleVersion: " + re.escape(version) + r"$", settings, re.M),
        "Commit the intended Unity bundleVersion before starting the draft",
    )


def check_windows(package, version):
    with zipfile.ZipFile(package) as z:
        info = json.loads(z.read("catquest-build.json").decode("utf-8-sig"))
        inventory = json.loads(z.read("catquest-package.json"))
        require(
            info["version"] == inventory["version"] == version
            and info["development"] is False
            and info["leaderboardConfigured"] is True
            and inventory["sqlite"] is True,
            "Invalid Windows build identity or inventory",
        )
        require(
            z.testzip() is None
            and {
                "CatQuest.exe", "CatQuestUpdater.exe", "UnityPlayer.dll",
                "CatQuest_Data/Plugins/x86_64/CatQuestWindowsPet.dll",
            } <= set(z.namelist()),
            "Incomplete Windows package",
        )


class Release:
    def __init__(self, version, sha):
        numeric(version)
        require(re.fullmatch("[a-f0-9]{40}", sha), "Expected full Git commit")
        self.version, self.sha = version, sha
        self.tag = "v" + version
        self.files = {
            "win": [f"CatQuest-{version}-win-x64.zip", MANIFEST],
            "mac": [f"CatQuest-{version}-mac-arm64.zip", f"CatQuest-{version}-mac-arm64.dmg", sparkle.FEED],
        }
        self.folder = ROOT / "Builds" / "Releases" / self.tag / sha
        self.rid = None

    def match(self, releases, draft=True):
        same = [r for r in releases if r["tag_name"] == self.tag]
        require(len(same) == 1, f"Expected one release for {self.tag}, found {len(same)}")
        r = same[0]
        require(
            r["draft"] is draft and not r["prerelease"] and r["target_commitish"] == self.sha,
            "Wrong release state or commit",
        )
        require(self.rid in (None, r["id"]), "Draft ID changed")
        self.rid = r["id"]
        return r

    def resolve(self, notes=None, published=False):
        releases = gh.releases()
        refs = gh.command(
            "git",
            "ls-remote",
            gh.WEB + ".git",
            "refs/heads/main",
            "refs/tags/" + self.tag,
            "refs/tags/" + self.tag + "^{}",
        )
        rows = {ref: value for value, ref in (line.split() for line in refs.splitlines())}
        tag_ref = "refs/tags/" + self.tag
        tagged = rows.get(tag_ref + "^{}", rows.get(tag_ref))
        require(tagged == self.sha or (tagged is None and not published), "Remote tag mismatch")
        if not published:
            latest = gh.api(gh.BASE + "/latest")["tag_name"]
            require(
                latest.startswith("v") and numeric(self.version) > numeric(latest[1:]),
                f"Version must exceed Latest ({latest})",
            )
        if notes is not None and not any(r["tag_name"] == self.tag for r in releases):
            require(rows.get("refs/heads/main") == self.sha, "Initialize from the current remote main")
            require(notes.strip() and len(notes.encode("utf-16-le")) <= 16000, "Invalid release notes")
            self.rid = gh.create(self.tag, self.sha, notes)["id"]
            releases = gh.releases()
        return self.match(releases, draft=not published)

    def build(self, platform, notes):
        check_source(self.version, self.sha)
        require(
            (platform == "mac" and sys.platform == "darwin")
            or (platform == "win" and sys.platform == "win32"),
            "Use the corresponding desktop OS",
        )
        if platform == "mac":
            require(os.environ.get("CATQUEST_SIGN_ID"), "Set CATQUEST_SIGN_ID first")
            require(shutil.which("dmgbuild"), "Activate the dmgbuild virtual environment")
            public_key = sparkle.public_key()
        expected = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
        work = self.folder / platform
        require(not work.exists(), f"Reuse upload or move the previous build aside: {work}")
        require(not any((ROOT / "Temp").glob("*.request")), "Resolve pending Editor requests first")
        gh.command("git", "lfs", "fsck", "--objects", "HEAD")
        require(
            not re.search(r"^[0-9a-f]+ - ", gh.command("git", "lfs", "ls-files"), re.MULTILINE),
            "Run git lfs pull before building",
        )
        editor = os.environ["UNITY_EDITOR"]
        output = work / "assets"
        output.mkdir(parents=True)
        player = work / "player"
        subprocess.run(
            [
                editor,
                "-batchmode",
                "-quit",
                "-projectPath",
                ROOT,
                "-buildTarget",
                "StandaloneOSX" if platform == "mac" else "Win64",
                "-executeMethod",
                "AppUpdateReleaseBuild.BuildDesktopBatch",
                "-logFile",
                work / "unity.log",
            ],
            env=dict(os.environ, CATQUEST_BUILD_DIR=str(player), CATQUEST_UNITY_VERSION=expected),
            check=True,
        )
        require((work / "build-result.txt").read_text().startswith("PASS "), "Unity build failed")
        check_source(self.version, self.sha)
        record = {"version": self.version, "commit": self.sha, "draft_id": self.rid, "platform": platform}
        package, second = [output / n for n in self.files[platform][:2]]
        if platform == "win":
            note_file = work / "notes.txt"
            note_file.write_bytes(notes.encode("utf-8"))
            subprocess.run(
                [
                    "powershell.exe",
                    "-NoProfile",
                    "-File",
                    "Tools/Publish-CatQuestPackage.ps1",
                    "-BuildDirectory",
                    player,
                    "-OutputDirectory",
                    output,
                    "-NotesFile",
                    note_file,
                ],
                check=True,
            )
            check_windows(package, self.version)
        else:
            record["notarization"], record["bundle_id"] = macos.package(work, package, second, self.version, public_key)
            sparkle.sign_feed(package, self.version, record["bundle_id"], notes, local_file(package))
            require(sparkle.public_key() == public_key, "Sparkle key changed during packaging")
        self.finish_build(platform, output, record)

    def finish_build(self, platform, output, record):
        record["files"] = {n: local_file(output / n) for n in self.files[platform]}
        self.validate_record(platform, record, record["files"])
        if platform == "win":
            self.validate_manifest((output / MANIFEST).read_bytes(), record["files"])
        else:
            self.validate_feed((output / sparkle.FEED).read_bytes(), record)
        (output / record_name(platform)).write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
        print("Ready for upload:", output)

    def validate_record(self, platform, record, files):
        require(
            record["commit"] == self.sha
            and record["version"] == self.version
            and record["platform"] == platform
            and record["draft_id"] == self.rid,
            f"Wrong {platform} commit, platform, version or draft",
        )
        require(
            record["files"] == {name: files[name] for name in self.files[platform]},
            f"{platform} asset checksum or size mismatch",
        )
        if platform == "mac":
            ids = set()
            for target in ("app", "dmg"):
                proof = record["notarization"][target]
                require(proof["status"] == "Accepted", f"{target} not notarized")
                ids.add(UUID(proof["id"]))
            require(len(ids) == 2, "Expected separate Apple submissions")

    def validate_feed(self, data, record):
        name = self.files["mac"][0]
        require(bool(record.get("bundle_id")), "Missing Mac bundle identifier")
        sparkle.validate(data, self.version, name, record["files"][name], record["bundle_id"])

    def validate_manifest(self, data, files):
        m = json.loads(data)
        package = self.files["win"][0]
        require(
            m["format"] == 1
            and m["version"] == self.version
            and m["url"] == f"{gh.WEB}/releases/download/{self.tag}/{package}"
            and m["size"] == files[package]["size"]
            and m["sha256"] == files[package]["sha256"]
            and isinstance(m["notes"], str)
            and len(m["notes"].encode("utf-16-le")) <= 16000,
            "Invalid Windows update manifest",
        )

    def remote(self):
        result = {}
        for item in gh.assets(self.rid):
            require(item["name"] not in result, "Duplicate draft attachment")
            result[item["name"]] = item
        return result

    def put(self, paths):
        remote = self.remote()
        pending = []
        for path in paths:
            expected = local_file(path)
            if path.name in remote:
                require(remote_file(remote[path.name]) == expected, f"Refusing to overwrite {path.name}")
                print("Already uploaded:", path.name)
            else:
                pending.append((path, expected))
        for path, expected in pending:
            print("Uploading", path.name, flush=True)
            item = gh.upload(self.rid, path)
            require(item["name"] == path.name and remote_file(item) == expected, "Upload mismatch")

    def upload(self, platform):
        folder = self.folder / platform / "assets"
        paths = [folder / name for name in self.files[platform]]
        record = folder / record_name(platform)
        files = {p.name: local_file(p) for p in paths}
        metadata = json.loads(record.read_bytes())
        self.validate_record(platform, metadata, files)
        if platform == "mac":
            self.validate_feed((folder / sparkle.FEED).read_bytes(), metadata)
        if platform == "win":
            self.validate_manifest(paths[1].read_bytes(), files)
        self.put(paths + [record])

    def verify(self):
        remote = self.remote()
        needed = {name for p in PLATFORMS for name in self.files[p] + [record_name(p)]}
        require(
            set(remote) - {SUMS} == needed,
            f"Missing or unexpected assets: {needed ^ (set(remote) - {SUMS})}",
        )
        files = {n: remote_file(remote[n]) for n in needed}
        for p in PLATFORMS:
            metadata = json.loads(read_small(remote[record_name(p)]))
            self.validate_record(p, metadata, files)
            if p == "mac":
                self.validate_feed(read_small(remote[sparkle.FEED]), metadata)
        manifest = read_small(remote[MANIFEST])
        self.validate_manifest(manifest, files)
        sums = "".join(f"{files[n]['sha256']}  {n}\n" for n in sorted(needed)).encode()
        if SUMS in remote:
            require(read_small(remote[SUMS]) == sums, "Checksum list mismatch")
        print(self.tag, self.sha, "release", self.rid, sorted(remote))
        return manifest, sums, SUMS in remote

    def publish(self):
        _, sums, _ = self.verify()
        require(input(f"Type {self.tag} to publish publicly as Latest: ") == self.tag, "Cancelled")
        self.resolve()
        require(self.verify()[1] == sums, "Assets changed after confirmation")
        self.folder.mkdir(parents=True, exist_ok=True)
        path = self.folder / SUMS
        path.write_bytes(sums)
        self.put([path])
        self.resolve()
        _, current, complete = self.verify()
        require(complete and current == sums, "Draft changed before publication")
        result = gh.publish(self.rid)
        require(result["draft"] is False, "Publication not confirmed")
        print(
            "Published:",
            result["html_url"],
            "Checking public downloads. Retry with check-public if needed.",
        )
        self.public()

    def public(self):
        self.resolve(published=True)
        manifest, _, complete = self.verify()
        require(complete, "Missing public checksums")
        feed = read_small(self.remote()[sparkle.FEED])
        gh.check_public(self.tag, manifest, self.files["mac"][:2] + [self.files["win"][0]], feed)
        print("Public downloads and Latest feed verified.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    commands.add_parser("init").add_argument("notes", type=Path)
    for action in ("build", "upload"):
        commands.add_parser(action).add_argument("platform", choices=PLATFORMS)
    for action in ("verify", "publish", "check-public"):
        commands.add_parser(action)
    args = parser.parse_args()
    notes = args.notes.read_text(encoding="utf-8-sig") if args.action == "init" else None
    os.chdir(ROOT)
    settings = (ROOT / "ProjectSettings/ProjectSettings.asset").read_text(encoding="utf-8")
    version = re.search(r"^  bundleVersion: (\S+)$", settings, re.M).group(1)
    release = Release(version, gh.command("git", "rev-parse", "HEAD"))
    if args.action == "check-public":
        release.public()
        return
    if args.action == "init":
        check_source(version, release.sha)
    draft = release.resolve(notes)
    print("Draft:", draft["html_url"], release.sha)
    if args.action == "build":
        release.build(args.platform, draft["body"])
    elif args.action == "upload":
        release.upload(args.platform)
    elif args.action == "verify":
        release.verify()
    elif args.action == "publish":
        release.publish()


if __name__ == "__main__":
    try:
        main()
    except (
        ValueError,
        RuntimeError,
        OSError,
        KeyError,
        TypeError,
        zipfile.BadZipFile,
        subprocess.CalledProcessError,
    ) as exc:
        sys.exit(f"Release stopped: {exc}")
