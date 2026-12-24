"""GitHub transport for a single repository. Never pass tokens on the command line."""

import http.client
import json
import os
from pathlib import Path
import subprocess
import urllib.parse
import urllib.request

REPO = "KJiShou/Cat-Quest"
WEB = "https://github.com/" + REPO
BASE = "repos/" + REPO + "/releases"


def command(*args, **options):
    return subprocess.check_output(args, **options).decode("utf-8").strip()


def api(path, *, method="GET", data=None, pages=False, binary=False):
    args = ["gh", "api", "--hostname", "github.com", "-X", method, path]
    if pages:
        args.extend(["--paginate", "--slurp"])
    if binary:
        args.extend(["-H", "Accept: application/octet-stream"])
    payload = None
    if data is not None:
        args.extend(["--input", "-"])
        payload = json.dumps(data).encode()
    response = subprocess.check_output(args, input=payload)
    return response if binary else json.loads(response)


def releases():
    return [r for page in api(BASE + "?per_page=100", pages=True) for r in page]


def create(tag, sha, notes):
    return api(
        BASE,
        method="POST",
        data=dict(
            tag_name=tag,
            target_commitish=sha,
            name="Cat Quest " + tag,
            body=notes,
            draft=True,
            prerelease=False,
        ),
    )


def assets(rid):
    return [a for page in api(f"{BASE}/{rid}/assets?per_page=100", pages=True) for a in page]


def download(asset):
    return api(f"{BASE}/assets/{asset['id']}", binary=True)


def upload(rid, path: Path):
    # Stream the file with a known length. No redirects or automatic replacement.
    token = command("gh", "auth", "token", "--hostname", "github.com")
    conn = http.client.HTTPSConnection("uploads.github.com", timeout=600)
    query = urllib.parse.urlencode({"name": path.name})
    try:
        with path.open("rb") as source:
            conn.request(
                "POST",
                f"/{BASE}/{int(rid)}/assets?{query}",
                body=source,
                headers={
                    "Authorization": "Bearer " + token,
                    "Content-Type": "application/octet-stream",
                    "Content-Length": str(os.fstat(source.fileno()).st_size),
                    "User-Agent": "CatQuest-release",
                },
            )
            response = conn.getresponse()
            if response.status != 201:
                raise RuntimeError(f"Upload {path.name}: HTTP {response.status}. Check draft before retry.")
            return json.load(response)
    finally:
        conn.close()


def publish(rid):
    return api(f"{BASE}/{rid}", method="PATCH", data={"draft": False, "make_latest": "true"})


def check_public(tag, manifest, names, appcast):
    latest = api(BASE + "/latest")
    if latest["tag_name"] != tag:
        raise RuntimeError("Latest has not switched to " + tag)
    # Use anonymous reads, exactly like the existing Windows updater.
    with urllib.request.urlopen(WEB + "/releases/latest/download/catquest-update.json", timeout=60) as r:
        if r.read(100000) != manifest:
            raise RuntimeError("Public Windows update feed does not match this release.")
    with urllib.request.urlopen(WEB + "/releases/latest/download/appcast.xml", timeout=60) as r:
        if r.read(128001) != appcast:
            raise RuntimeError("Public Mac update feed does not match this release.")
    for name in names:
        url = f"{WEB}/releases/download/{tag}/{name}"
        with urllib.request.urlopen(
            urllib.request.Request(url, headers={"Range": "bytes=0-0"}), timeout=60
        ) as r:
            if not r.read(1):
                raise RuntimeError("Empty public asset: " + name)
