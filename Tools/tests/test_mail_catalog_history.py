import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from isolated_git import fixture_environment

ROOT = Path(__file__).resolve().parents[2]
VALIDATOR = ROOT / "Tools/validate_mail_catalog.py"
CATALOG = Path("docs/mail/catalog.json")


class PublishedMailHistory(unittest.TestCase):
    def setUp(self):
        self.git_env = fixture_environment()
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.repo = Path(temp.name)
        self.script = self.repo / "Tools" / VALIDATOR.name
        self.script.parent.mkdir()
        self.script.write_bytes(VALIDATOR.read_bytes())
        self.catalog = self.repo / CATALOG
        self.catalog.parent.mkdir(parents=True)
        self.letter = json.loads((ROOT / "docs/mail/example.json").read_bytes())["letters"][0]
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.name", "Fixture")
        self.git("config", "user.email", "fixture@invalid.example")
        self.write(self.letter)
        self.publish()

    def git(self, *args):
        return subprocess.run(["git", *args], cwd=self.repo, env=self.git_env, check=True, capture_output=True)

    def publish(self):
        self.git("add", "-A")
        self.git("-c", "commit.gpgSign=false", "commit", "-qm", "fixture")

    def write(self, *letters):
        self.catalog.write_text(json.dumps({"format": 1, "letters": letters}), encoding="utf-8")

    def validate(self, valid):
        run = subprocess.run([sys.executable, self.script], cwd=self.repo, env=self.git_env, capture_output=True, text=True)
        self.assertEqual(run.returncode, 0 if valid else 1, run.stderr)
        if not valid:
            self.assertIn(self.letter["id"], run.stderr)

    def test_withdrawal(self):
        self.write()
        self.validate(True)

    def test_reintroduction(self):
        self.write()
        self.publish()
        self.write(self.letter)
        self.validate(False)

    def test_copy_edit(self):
        self.write(dict(self.letter, body="New copy"))
        self.validate(True)

    def test_attachment_change(self):
        self.write(dict(self.letter, fishCoins=self.letter["fishCoins"] + 1))
        self.validate(False)

    def test_new_campaign(self):
        self.write(self.letter, dict(self.letter, id="new-campaign"))
        self.validate(True)

    def test_catalog_deletion(self):
        self.catalog.unlink()
        self.publish()
        self.write(self.letter)
        self.validate(False)

    def test_surviving_campaign(self):
        other = dict(self.letter, id="other")
        self.write(self.letter, other)
        self.publish()
        self.write(other)
        self.publish()
        self.write(dict(other, title="Edited"))
        self.validate(True)

    def test_unrelated_commit_after_retirement(self):
        self.write()
        self.publish()
        (self.repo / "unrelated").touch()
        self.publish()
        self.write(self.letter)
        self.validate(False)

    def test_unpublished_branch_withdrawal(self):
        self.git("checkout", "-qb", "draft")
        self.write()
        self.publish()
        self.write(dict(self.letter, body="Revised before publication"))
        self.publish()
        self.git("checkout", "-q", "main")
        self.git("-c", "commit.gpgSign=false", "merge", "--no-ff", "-qm", "publish", "draft")
        self.validate(True)

    def test_published_ref_takes_priority_over_local_draft(self):
        self.write()
        self.publish()
        self.git("update-ref", "refs/remotes/origin/main", "HEAD")
        self.git("checkout", "-q", "--detach", "HEAD^")
        self.validate(False)


if __name__ == "__main__":
    unittest.main()
