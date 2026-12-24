"""Pinned Sparkle SDK, native bridge and signed Cat Quest appcast."""
import base64
import hashlib
from pathlib import Path
import plistlib
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
VERSION = "2.11.1"
DIGEST = "d1ab0b72bb04127d1bc3c530a65521a69399149c772d18937e4b5a18a73ade98"
SDK = HERE.parents[1] / "Builds" / ("Sparkle-" + VERSION)
ACCOUNT = "CatQuest-Sparkle"
FEED = "appcast.xml"
RELEASES = "https://github.com/KJiShou/Cat-Quest/releases"
NS = "http://www.andymatuschak.org/xml-namespaces/sparkle"
S = "{" + NS + "}"
ET.register_namespace("sparkle", NS)


def setup():
    if SDK.is_dir():
        return
    SDK.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=SDK.parent) as folder:
        archive = Path(folder) / "sdk.tar.xz"
        url = f"https://github.com/sparkle-project/Sparkle/releases/download/{VERSION}/Sparkle-{VERSION}.tar.xz"
        subprocess.run(["curl", "-fsSL", "--retry", "2", "-o", archive, url], check=True)
        if hashlib.sha256(archive.read_bytes()).hexdigest() != DIGEST:
            raise ValueError("Unexpected Sparkle SDK digest")
        dest = Path(folder) / "sdk"
        dest.mkdir()
        subprocess.run(["tar", "-xf", archive, "-C", dest], check=True)
        dest.rename(SDK)


def public_key():
    setup()
    key = subprocess.check_output([SDK / "bin/generate_keys", "--account", ACCOUNT, "-p"], text=True).strip()
    if len(base64.b64decode(key, validate=True)) != 32:
        raise ValueError("Missing Sparkle signing key")
    return key


def embed(contents, version, key, sign):
    frameworks = contents / "Frameworks"
    frameworks.mkdir(exist_ok=True)
    target = frameworks / "Sparkle.framework"
    shutil.copytree(SDK / target.name, target, symlinks=True)
    nested = target / "Versions/B"
    for item in [*sorted((nested / "XPCServices").glob("*.xpc")), nested / "Autoupdate",
                 nested / "Updater.app", target]:
        subprocess.run([*sign, item], check=True)
    subprocess.run(["xcrun", "clang", "-arch", "arm64", "-fobjc-arc", "-dynamiclib",
                    "-mmacosx-version-min=12.0", "-F", SDK, "-framework", "Cocoa", "-framework", "Sparkle",
                    "-Wl,-rpath,@loader_path", HERE / "MacUpdates.m", "-o", frameworks / "MacUpdates.dylib"], check=True)
    shutil.copyfile(SDK / "LICENSE", contents / "Resources/Sparkle-LICENSE.txt")
    path = contents / "Info.plist"
    info = plistlib.loads(path.read_bytes())
    info.update(CFBundleVersion=version, SUFeedURL=f"{RELEASES}/latest/download/{FEED}",
                SUPublicEDKey=key, SURequireSignedFeed=True, SURequireFeedBundleIdentifier=True,
                SUVerifyUpdateBeforeExtraction=True, SUEnableAutomaticChecks=False,
                SUAutomaticallyUpdate=False, SUEnableJavaScript=False)
    path.write_bytes(plistlib.dumps(info))
    return info["CFBundleIdentifier"]


def xml(version, identifier, notes, package, identity, signature):
    root = ET.Element("rss", version="2.0")
    channel = ET.SubElement(root, "channel")
    ET.SubElement(channel, "title").text = "Cat Quest"
    ET.SubElement(channel, S + "bundleIdentifier").text = identifier
    item = ET.SubElement(channel, "item")
    ET.SubElement(item, "title").text = "Cat Quest " + version
    for field in ("version", "shortVersionString"):
        ET.SubElement(item, S + field).text = version
    ET.SubElement(item, "description", {S + "format": "plain-text"}).text = notes
    ET.SubElement(item, "enclosure", {
        "url": f"{RELEASES}/download/v{version}/{package}", "type": "application/octet-stream",
        "length": str(identity["size"]), "sha256": identity["sha256"], S + "edSignature": signature})
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def sign_feed(archive, version, identifier, notes, identity, options=("--account", ACCOUNT)):
    tool = [SDK / "bin/sign_update", *options]
    signature = subprocess.check_output([*tool, "-p", archive], text=True).strip()
    subprocess.run([*tool, "--verify", archive, signature], check=True)
    feed = archive.with_name(FEED)
    feed.write_bytes(xml(version, identifier, notes, archive.name, identity, signature))
    subprocess.run([*tool, feed], check=True)
    subprocess.run([*tool, "--verify", feed], check=True)


def validate(data, version, package, identity, identifier):
    try:
        root = ET.fromstring(data)
    except ET.ParseError as error:
        raise ValueError("Malformed Mac appcast") from error
    item = root.find("channel/item")
    if (len(root.findall("channel")) != 1 or len(root.findall("channel/item")) != 1
            or root.findtext("channel/" + S + "bundleIdentifier") != identifier
            or item.findtext(S + "version") != version or item.findtext(S + "shortVersionString") != version
            or len(item.findall("enclosure")) != 1):
        raise ValueError("Unexpected Mac appcast version or bundle")
    attrs = item.find("enclosure").attrib
    if (attrs.get("url") != f"{RELEASES}/download/v{version}/{package}"
            or attrs.get("length") != str(identity["size"]) or attrs.get("sha256") != identity["sha256"]
            or len(base64.b64decode(attrs.get(S + "edSignature", ""), validate=True)) != 64
            or not re.search(rb"<!-- sparkle-signatures:\s+edSignature: [A-Za-z0-9+/]{86}==\s+length: \d+\s+-->\s*$", data)):
        raise ValueError("Invalid Mac appcast archive or signature")


if __name__ == "__main__":
    setup()
    print(SDK)
