import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from isolated_git import fixture_environment

CHECK = Path(__file__).resolve().parents[1] / "validate_unity_meta.py"


class AssetIdentity(unittest.TestCase):
    def setUp(self):
        self.git_env = fixture_environment()
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.repo = Path(temp.name)
        self.assets = self.repo / "Assets"
        self.assets.mkdir()
        self.git("init", "-q")
        self.git("config", "user.name", "Fixture")
        self.git("config", "user.email", "fixture@invalid.example")
        self.asset = self.assets / "Original.asset"
        self.asset.write_text("existing asset")
        self.meta = self.assets / "Original.asset.meta"
        self.meta.write_text("fileFormatVersion: 2\nguid: " + "1" * 32 + "\n")
        self.commit()

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.repo, env=self.git_env, capture_output=True, check=True)

    def commit(self):
        self.git("add", "-A")
        self.git("-c", "commit.gpgSign=false", "commit", "-qm", "fixture")

    def check(self, expected=None):
        self.commit()
        run = subprocess.run([sys.executable, CHECK, "HEAD^", "HEAD"], cwd=self.repo,
                             env=self.git_env, capture_output=True, text=True)
        self.assertEqual(run.returncode, int(expected is not None), run.stderr)
        if expected:
            self.assertIn(expected, run.stderr)

    def native_bundle(self):
        contents = self.assets / "Pet.bundle" / "Contents"
        (contents / "MacOS").mkdir(parents=True)
        (contents / "Info.plist").write_text("plist")
        (contents / "MacOS" / "Pet").write_text("native")
        return self.assets / "Pet.bundle.meta"

    def test_bundle_is_one_imported_asset(self):
        self.native_bundle().write_text("guid: " + "2" * 32 + "\nfolderAsset: yes\nPluginImporter:\n")
        self.check()
        (self.assets / "Pet.bundle/Contents/MacOS/Pet").write_text("updated")
        self.check()

    def test_bundle_requires_outer_metadata(self):
        self.native_bundle()
        self.check("Missing metadata: Assets/Pet.bundle")

    def test_regular_directory_with_bundle_suffix_is_checked(self):
        folder = self.assets / "Other.bundle"
        folder.mkdir()
        (folder / "New.asset").touch()
        self.check("Missing metadata: Assets/Other.bundle/New.asset")

    def test_rename(self):
        self.asset.rename(self.assets / "With space.asset")
        self.meta.rename(self.assets / "With space.asset.meta")
        self.check()

    def test_orphan_after_delete(self):
        self.asset.unlink()
        self.check("Asset removed without its metadata")

    def test_duplicate_new_guid(self):
        (self.assets / "Other.asset").write_text("new")
        (self.assets / "Other.asset.meta").write_bytes(self.meta.read_bytes())
        self.check("duplicate GUID")

    def test_replaced_guid(self):
        self.meta.write_text("guid: " + "2" * 32 + "\n")
        self.check("Changed GUID")

    def test_new_asset_without_metadata(self):
        (self.assets / "New.asset").touch()
        self.check("Missing metadata")

    def test_removed_metadata(self):
        self.meta.unlink()
        self.check("Removed metadata")

    def test_intentional_pair_deletion(self):
        self.asset.unlink()
        self.meta.unlink()
        self.check()

    def test_empty_folder_metadata(self):
        (self.assets / "Empty.meta").write_text("guid: " + "3" * 32 + "\nfolderAsset: yes\n")
        self.check()

    def test_new_nested_asset_requires_folder_metadata(self):
        folder = self.assets / "New"
        folder.mkdir()
        (folder / self.asset.name).write_text("new")
        (folder / self.meta.name).write_text("guid: " + "4" * 32 + "\n")
        self.check("Missing directory metadata: Assets/New")

    def test_moved_meta_cannot_orphan_retained_asset(self):
        (self.assets / "Other.asset").write_text("new")
        self.meta.rename(self.assets / "Other.asset.meta")
        self.check("Removed metadata from a retained asset")


if __name__ == "__main__":
    unittest.main()
