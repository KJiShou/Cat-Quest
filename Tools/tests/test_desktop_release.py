"""Exercise release barriers using an in-memory GitHub and disposable local files."""

from contextlib import redirect_stdout
import io
import os
import subprocess
from isolated_git import fixture_environment
import json
from pathlib import Path
import sys
import tempfile
import zipfile
import unittest
from unittest.mock import patch
from uuid import uuid4

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "release"))
import release as tool

sys.path.pop(0)


class UnityCheckout(unittest.TestCase):
    def test_only_settings_trailing_spaces_are_allowed(self):
        with (
            tempfile.TemporaryDirectory() as folder,
            patch.dict(os.environ, fixture_environment(), clear=True),
        ):
            root = Path(folder)

            def git(*args):
                return subprocess.check_output(["git", *args], cwd=root).decode().strip()

            git("init", "-q")
            settings = root / "ProjectSettings/ProjectSettings.asset"
            settings.parent.mkdir()
            data = "  bundleVersion: 1.5.5\n  m_SubKind:\n"
            settings.write_text(data)
            code = root / "game.cs"
            code.write_text("class Game {}\n")
            git("add", ".")
            git("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "fixture")
            sha = git("rev-parse", "HEAD")
            old = Path.cwd()
            try:
                os.chdir(root)
                with patch.object(tool, "ROOT", root):
                    settings.write_text(data.replace("Kind:", "Kind: "))
                    tool.check_source("1.5.5", sha)
                    settings.write_text(data.replace("Kind:", "Kind: 1"))
                    with self.assertRaises(ValueError):
                        tool.check_source("1.5.5", sha)
                    settings.write_text(data)
                    code.write_text("class Game {} \n")
                    with self.assertRaises(ValueError):
                        tool.check_source("1.5.5", sha)
            finally:
                os.chdir(old)


class DesktopRelease(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.enter(redirect_stdout(io.StringIO()))
        self.github = self.enter(patch.object(tool, "gh", autospec=True))
        self.github.WEB = "https://github.com/KJiShou/Cat-Quest"
        self.github.BASE = "repos/KJiShou/Cat-Quest/releases"
        self.payloads = {}
        self.r = r = tool.Release("1.5.5", "a" * 40)
        r.folder = Path(temp.name)
        self.draft = dict(
            tag_name=r.tag,
            target_commitish=r.sha,
            id=99,
            draft=True,
            body="Notes",
            prerelease=False,
            html_url="https://example.com",
        )
        self.github.command.return_value = r.sha + "\trefs/heads/main"
        self.github.api.return_value = {"tag_name": "v1.5.4"}
        self.github.releases.return_value = [self.draft]
        self.github.assets.side_effect = lambda rid: [self.item(n) for n in self.payloads]
        self.github.upload.side_effect = self.upload
        self.github.download.side_effect = lambda item: self.payloads[item["name"]]
        self.github.publish.side_effect = self.publish
        self.github.check_public.return_value = None
        r.resolve()
        for p in tool.PLATFORMS:
            folder = r.folder / p / "assets"
            folder.mkdir(parents=True)
            package, other = [folder / name for name in r.files[p][:2]]
            package.write_bytes(b"package")
            record = dict(version=r.version, commit=r.sha, platform=p, draft_id=r.rid)
            if p == "win":
                identity = tool.local_file(package)
                other.write_text(
                    json.dumps(
                        dict(
                            format=1,
                            version=r.version,
                            notes="Notes",
                            url=f"{self.github.WEB}/releases/download/{r.tag}/{package.name}",
                            **identity,
                        )
                    )
                )
            else:
                other.write_bytes(b"image")
                record["bundle_id"] = "test.catquest"
                signature = "A" * 86 + "=="
                xml = tool.sparkle.xml(r.version, record["bundle_id"], "Notes", package.name,
                                       tool.local_file(package), signature)
                (folder / tool.sparkle.FEED).write_bytes(
                    xml + f"<!-- sparkle-signatures:\nedSignature: {signature}\nlength: {len(xml)}\n-->".encode())
                record["notarization"] = {
                    key: dict(status="Accepted", id=str(uuid4())) for key in ("app", "dmg")
                }
            record["files"] = {n: tool.local_file(folder / n) for n in r.files[p]}
            (folder / tool.record_name(p)).write_text(json.dumps(record))

    def enter(self, manager):
        result = manager.__enter__()
        self.addCleanup(manager.__exit__, None, None, None)
        return result

    def item(self, name):
        blob = self.payloads[name]
        return dict(
            name=name,
            state="uploaded",
            size=len(blob),
            digest="sha256:" + tool.hashlib.sha256(blob).hexdigest(),
        )

    def upload(self, rid, path):
        self.assertEqual(rid, 99)
        self.assertNotIn(path.name, self.payloads)
        self.payloads[path.name] = path.read_bytes()
        return self.item(path.name)

    def publish(self, rid):
        self.assertEqual(99, rid)
        self.draft["draft"] = False
        self.github.command.return_value += "\n" + self.r.sha + "\trefs/tags/" + self.r.tag
        return self.draft

    def both(self, order=("win", "mac")):
        for p in order:
            self.r.upload(p)
        self.r.verify()

    def test_finish_build_generates_file_metadata_before_validating_feeds(self):
        for platform in tool.PLATFORMS:
            with self.subTest(platform=platform):
                folder = self.r.folder / platform / "assets"
                path = folder / tool.record_name(platform)
                expected = json.loads(path.read_bytes())
                record = dict(expected)
                del record["files"]
                path.unlink()
                self.r.finish_build(platform, folder, record)
                self.assertEqual(json.loads(path.read_bytes()), expected)

    def test_mac_feed_must_match_archive(self):
        self.both()
        name = tool.sparkle.FEED
        original = self.payloads[name]
        record = json.loads(self.payloads["build-mac.json"])
        for value in (b"1.5.5", b"test.catquest", b"edSignature", b"sha256", b"length=", b"sparkle-signatures"):
            with self.subTest(value=value):
                changed = original.replace(value, b"bad")
                self.assertNotEqual(changed, original)
                self.payloads[name] = changed
                record["files"][name] = dict(sha256=tool.hashlib.sha256(changed).hexdigest(), size=len(changed))
                self.payloads["build-mac.json"] = json.dumps(record).encode()
                with self.assertRaises(ValueError):
                    self.r.verify()

    def test_mac_first_then_manual_publish(self):
        self.both(("mac", "win"))
        self.github.publish.assert_not_called()
        with patch("builtins.input", return_value=self.r.tag):
            self.r.publish()
        self.assertIn(tool.SUMS, self.payloads)
        self.github.publish.assert_called_once_with(99)
        self.github.check_public.assert_called_once()

    def test_first_machine_initializes_one_draft(self):
        self.r.rid = None
        self.github.releases.side_effect = [[], [self.draft]]
        self.github.create.return_value = self.draft
        self.r.resolve("Notes")
        self.github.create.assert_called_once_with(self.r.tag, self.r.sha, "Notes")
        self.assertEqual(self.r.rid, 99)

    def test_package_checks_use_embedded_windows_identity(self):
        package = self.r.folder / "fixture.zip"
        for development, configured, pet in [
            (True, True, True), (False, False, True), (False, True, False), (False, True, True)
        ]:
            with zipfile.ZipFile(package, "w") as z:
                for name in ["CatQuest.exe", "CatQuestUpdater.exe", "UnityPlayer.dll"]:
                    z.writestr(name, b"fixture")
                if pet:
                    z.writestr("CatQuest_Data/Plugins/x86_64/CatQuestWindowsPet.dll", b"fixture")
                z.writestr(
                    "catquest-build.json",
                    json.dumps(
                        dict(
                            version=self.r.version,
                            leaderboardConfigured=configured,
                            development=development,
                        )
                    ),
                )
                z.writestr("catquest-package.json", json.dumps(dict(version=self.r.version, sqlite=True)))
            if development or not configured or not pet:
                with self.assertRaises(ValueError):
                    tool.check_windows(package, self.r.version)
            else:
                tool.check_windows(package, self.r.version)

    def test_missing_digest_and_partial_upload_fail_closed(self):
        self.both()
        items = [self.item(name) for name in self.payloads]
        self.github.assets.side_effect = None
        self.github.assets.return_value = items
        items[0]["state"] = "starter"
        with self.assertRaises(ValueError):
            self.r.verify()
        items[0].update(state="uploaded", digest=None)
        with self.assertRaises(ValueError):
            self.r.verify()

    def test_existing_draft_reused(self):
        self.r.resolve("same release")
        self.github.create.assert_not_called()

    def test_duplicate_or_replaced_draft(self):
        for releases in [
            [self.draft] * 2,
            [dict(self.draft, id=101)],
            [dict(self.draft, draft=False)],
            [dict(self.draft, target_commitish="b" * 40)],
        ]:
            with self.assertRaises(ValueError):
                self.r.match(releases)

    def test_conflicting_tag_and_older_version(self):
        self.github.command.return_value = "b" * 40 + "\trefs/tags/v1.5.5"
        with self.assertRaises(ValueError):
            self.r.resolve("Notes")
        self.github.command.return_value = ""
        self.github.api.return_value = {"tag_name": "v1.5.6"}
        with self.assertRaises(ValueError):
            self.r.resolve("Notes")
        self.github.create.assert_not_called()

    def test_partial_upload_retry_and_same_name_conflict(self):
        self.r.upload("win")
        del self.payloads["build-win.json"]
        self.r.upload("win")
        self.assertEqual(4, self.github.upload.call_count)
        self.payloads[tool.MANIFEST] = b"other"
        with self.assertRaises(ValueError):
            self.r.upload("win")
        self.assertEqual(4, self.github.upload.call_count)

    def test_missing_or_malformed_packages(self):
        self.r.upload("win")
        with self.assertRaises(ValueError):
            self.r.publish()
        self.r.upload("mac")
        self.payloads[self.r.files["mac"][1]] = b"wrong"
        with self.assertRaises(ValueError):
            self.r.publish()
        self.github.publish.assert_not_called()

    def test_wrong_provenance_or_notarization(self):
        self.both()
        name = "build-mac.json"
        original = json.loads(self.payloads[name])
        for key, value in [
            ("version", "1.5.6"),
            ("commit", "c" * 40),
            ("draft_id", 1),
            ("platform", "win"),
        ]:
            self.payloads[name] = json.dumps(dict(original, **{key: value})).encode()
            with self.assertRaises(ValueError):
                self.r.verify()
        original["notarization"]["app"]["status"] = "Invalid"
        self.payloads[name] = json.dumps(original).encode()
        with self.assertRaises(ValueError):
            self.r.publish()
        self.github.publish.assert_not_called()

    def test_wrong_update_feed(self):
        self.both()
        files = {n: tool.remote_file(self.item(n)) for n in self.payloads}
        for key, value in [
            ("url", "https://example.com/other"),
            ("sha256", "0" * 64),
            ("size", 1),
            ("format", 2),
            ("version", "1.5.4"),
        ]:
            m = json.loads(self.payloads[tool.MANIFEST])
            m[key] = value
            with self.assertRaises(ValueError):
                self.r.validate_manifest(json.dumps(m), files)

    def test_manual_cancel_and_change_after_confirmation(self):
        self.both()
        with patch("builtins.input", return_value="no"), self.assertRaises(ValueError):
            self.r.publish()

        def change(_):
            self.payloads["unexpected.zip"] = b"other"
            return self.r.tag

        with patch("builtins.input", side_effect=change), self.assertRaises(ValueError):
            self.r.publish()
        self.github.publish.assert_not_called()
        self.assertNotIn(tool.SUMS, self.payloads)
