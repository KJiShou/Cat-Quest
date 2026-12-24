"""Apple Silicon packaging. Only the final app and its installers leave the build folder."""

import json
import os
from pathlib import Path
import plistlib
import subprocess
import sys
import tempfile

import sparkle

HERE = Path(__file__).resolve().parent
APP = "Cat Quest.app"


def run(*args, **kwargs):
    subprocess.run(args, check=True, **kwargs)


def version_of(app):
    with (app / "Contents/Info.plist").open("rb") as stream:
        return plistlib.load(stream)["CFBundleShortVersionString"]


def verify_app(app, version):
    if version_of(app) != version:
        raise ValueError("Mac bundle version differs from the release")
    run("lipo", app / "Contents/MacOS/Cat Quest", "-verify_arch", "arm64")
    run("codesign", "--verify", "--deep", "--strict", app)
    run("xcrun", "stapler", "validate", app)
    run("spctl", "--assess", "--type", "exec", "--verbose=2", app)


def verify_packages(archive, image, version):
    run("codesign", "--verify", image)
    run("xcrun", "stapler", "validate", image)
    run("spctl", "-a", "-t", "open", "--context", "context:primary-signature", "-vv", image)
    run("hdiutil", "verify", image, stdout=subprocess.DEVNULL)
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        run("ditto", "-x", "-k", archive, root)
        verify_app(root / APP, version)
        # Never recursively clean a mountpoint if detaching fails.
        mount = Path(tempfile.mkdtemp())
        run("hdiutil", "attach", "-readonly", "-nobrowse", "-mountpoint", mount, image)
        try:
            if os.readlink(mount / "Applications") != "/Applications":
                raise ValueError("Incorrect Applications link")
            verify_app(mount / APP, version)
            run("diff", "-qr", root / APP, mount / APP)
        finally:
            run("hdiutil", "detach", mount)
            if mount.exists():
                mount.rmdir()


def notarize(payload, target, report):
    profile = os.environ.get("CATQUEST_NOTARY_PROFILE", "CatQuest-Notarization")
    with report.open("wb") as log:
        run(
            "xcrun",
            "notarytool",
            "submit",
            payload,
            "--keychain-profile",
            profile,
            "--wait",
            "--output-format",
            "json",
            stdout=log,
        )
    response = json.loads(report.read_bytes())
    if response["status"] != "Accepted":
        raise RuntimeError(f"Notarization failed. See {report}")
    run("xcrun", "stapler", "staple", target)
    run("xcrun", "stapler", "validate", target)
    return {"status": response["status"], "id": response["id"]}


def disk_image(app, image, work):
    run("clang", "-framework", "Cocoa", HERE / "layout.m", "-o", work / "layout")
    run(work / "layout", cwd=work)
    run(
        "dmgbuild",
        "-s",
        HERE / "settings.py",
        "Cat Quest",
        image,
        cwd=work,
        env=dict(os.environ, CATQUEST_APP=str(app)),
    )


def package(work, archive, image, version, public_key):
    if sys.platform != "darwin":
        raise RuntimeError("Mac packaging requires macOS")
    identity = os.environ["CATQUEST_SIGN_ID"]
    if not identity or identity == "-":
        raise ValueError("Set CATQUEST_SIGN_ID to a Developer ID Application identity")
    app = work / "player" / APP
    if version_of(app) != version:
        raise ValueError("Unexpected Unity version in Info.plist")
    contents = app / "Contents"
    sign = ["codesign", "--force", "--timestamp", "--options", "runtime", "--sign", identity]
    identifier = sparkle.embed(contents, version, public_key, sign)
    for pattern in ("Frameworks/*.dylib", "PlugIns/*.dylib", "PlugIns/*.bundle", "PlugIns/ARM64/*.bundle"):
        for binary in sorted(contents.glob(pattern)):
            run(*sign, binary)
    run(*sign, "--entitlements", HERE / "jit.plist", app)
    run("codesign", "--verify", "--deep", "--strict", app)
    submit = work / "submit.zip"
    run("ditto", "-c", "-k", "--keepParent", "--sequesterRsrc", app, submit)
    app_result = notarize(submit, app, work / "app-notary.json")
    verify_app(app, version)
    run("ditto", "-c", "-k", "--keepParent", "--sequesterRsrc", app, archive)
    disk_image(app, image, work)
    run(
        "codesign",
        "--force",
        "--timestamp",
        "--identifier",
        "com.kjishou.catquest.dmg",
        "--sign",
        identity,
        image,
    )
    dmg_result = notarize(image, image, work / "dmg-notary.json")
    verify_packages(archive, image, version)
    return {"app": app_result, "dmg": dmg_result}, identifier
