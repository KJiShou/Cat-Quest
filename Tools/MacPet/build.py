"""Build the Unity macOS plug-in from the project's existing Focus clips and UI."""
from pathlib import Path
import plistlib
import zipfile
import re
import shutil
import struct
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
NINJA = ROOT / "Assets/Packages/Character/Spine 2D Ninja Cats Character Set/Source/Ninja Cats Spine.zip"
FOCUS = ROOT / "Assets/Animations/Focus"
ISLAND = ROOT / "Assets/Packages/2D Fantasy sprite bundle/Island pack/Sprites/main water ferr.png"
UI = ROOT / "Assets/Packages/UI/Layer Lab/GUI Pro-SimpleCasual/ResourcesData/Sprites/Components"
NAME = "CatQuestMacPet"


def sprite_tracks(name):
    clip = (FOCUS / (name + ".anim")).read_text()
    duration = float(re.search(r"m_StopTime: (\S+)", clip)[1])
    curves = clip.split("  m_PPtrCurves:", 1)[1].split("  m_SampleRate:", 1)[0]
    tracks = {}
    for curve in curves.split("    curve:\n")[1:]:
        path = re.search(r"    attribute: m_Sprite\n    path: (.+)", curve)
        if path:
            tracks[path[1]] = re.findall(r"time: (\S+)\s+value: \{fileID: \d+, guid: (\w+)", curve)
    return duration, tracks


def artwork():
    # Keep Unity's authored keys. The cat and acorn share one training clock.
    files = {re.search(r"^guid: (\w+)", meta.read_text(), re.M)[1]: meta.with_suffix("")
             for meta in (FOCUS / "AcornFrames").glob("*.png.meta")}
    frames, indices = [], {}
    data = {}

    def track(curve, duration, size):
        keys, times = [], []
        for time, guid in curve:
            if guid not in indices:
                png = files[guid].read_bytes()
                if struct.unpack(">II", png[16:24]) != size:
                    raise ValueError(f"Check the PetArt crop for {files[guid]}")
                indices[guid] = len(frames)
                frames.append(png)
            index = indices[guid]
            if not keys or index != keys[-1]:
                keys.append(index)
                times.append(float(time) / duration)
        if not keys or times[0] != 0 or times[-1] >= 1 or any(a >= b for a, b in zip(times, times[1:])):
            raise ValueError("Invalid Focus sprite key times")
        return dict(duration=duration, frames=keys, times=times + [1.0])


    length, training = sprite_tracks("FocusTrainingLoop")
    # FocusAnimationSetup starts the acorn's reaction with the first Walk key.
    hit = [float(t) for t, guid in training["Acorn"] if files[guid].stem == "Acorn_Walk_000"]
    if not hit or length != 2.2 or hit[0] != .45:
        raise ValueError("Check the Acorn reaction in FocusTrainingLoop")
    data["hitTime"] = hit[0]
    # Bind the hand-keyed joint curves to the actual sprite switches in
    # FocusTrainingLoop. FocusIdle retimes the 24 Hz source clip to one second.
    sprites = NINJA.parents[1] / "Characters/PNG Image Sequence/Ninja"
    slash = {re.search(r"^guid: (\w+)", meta.read_text(), re.M)[1]
             for meta in (sprites / "slash").glob("*.png.meta")}
    ninja = training["Training Ninja"]
    start = next(float(t) for t, g in ninja if g in slash)
    end = next(float(t) for t, g in ninja if float(t) > start and g not in slash)
    _, breathing = sprite_tracks("FocusIdle")
    keys = breathing["Training Ninja"]
    period = next(float(t) for t, g in keys if float(t) > .5 and g == keys[0][1])
    if not 0 < start < hit[0] < end < length or not .5 < period < 2:
        raise ValueError("Check the Ninja tracks in FocusIdle and FocusTrainingLoop")
    data.update(slashBegin=start, slashEnd=end, idlePeriod=period)
    # Walk already contains an entire jump. Loop the authored idle poses instead,
    # with one continuous physical recoil driven by the original contact time.
    idle = list(dict.fromkeys(guid for _, guid in training["Acorn"] if files[guid].stem.startswith("Acorn_Idle_")))
    data["Acorn"] = track([(i * length / len(idle), guid) for i, guid in enumerate(idle)], length, (512, 512))
    data["Acorn"]["idlePeriod"] = len(idle) / 60
    # Source artwork is shipped with the project. Only the parts used by the rig are baked.
    parts = {}
    with zipfile.ZipFile(NINJA) as source:
        for name in ("tail leg_l_side leg_r_side arm_l arm_r body ear_l ear_r head hood band band_tail_a "
                     "eye_l eye_r pupil_l pupil_r mask hand_holding weapon mouth band_tail_b hips "
                     "vfx/slash/slash_0 vfx/slash/slash_1 vfx/slash/slash_2 vfx/slash/slash_3").split():
            png = source.read(f"Ninja Cats Spine/Ninja/library/{name}.png")
            parts[name] = len(frames)
            frames.append(png)
    data["parts"] = parts
    data["images"] = frames
    # The grassy top edge from the FocusPageStage Island ground SpriteShape.
    data["island"] = ISLAND.read_bytes()
    if struct.unpack(">II", data["island"][16:24]) != (1446, 950):
        raise ValueError("Check the island sprite rectangles in BakeArt")
    # The same nine-slice artwork as FocusCancelConfirmation and the SimpleCasual
    # Round03 button group. Store a single binary resource in the native bundle.
    for key, path in {
        "panel": "Popup/Popup_Demo_Light/Popup00_Frame1.png",
        "primary": "Button/Button_Demo_Common/Btn_Rectangle00_n_Blue.png",
        "secondary": "Button/Button_Custom/Btn_Rectangle00_n_White1.png",
        "selected": "Button/Button_Demo_Common/Btn_Rectangle03_Blue1.png",
    }.items():
        data[key] = (UI / path).read_bytes()
    for weight in ("Bold", "SemiBold"):
        data[weight] = (ROOT / "Assets/Fonts" / f"Fredoka-{weight}.ttf").read_bytes()
    return data


def main():
    data = artwork()
    dest = ROOT / "Assets/Plugins" / (NAME + ".bundle")
    # Keep Unity from seeing a half-compiled plug-in. Rebuild with the Editor
    # closed if the current Editor process has already loaded the native code.
    with tempfile.TemporaryDirectory() as temp:
        bundle = Path(temp) / dest.name
        contents = bundle / "Contents"
        (contents / "MacOS").mkdir(parents=True)
        (contents / "Resources").mkdir()
        info = dict(CFBundleExecutable=NAME, CFBundleIdentifier="com.catquest.MacPet",
                    CFBundlePackageType="BNDL", CFBundleVersion="4", LSMinimumSystemVersion="12.0")
        (contents / "Info.plist").write_bytes(plistlib.dumps(info))
        pack = contents / "Resources/Pet.plist"
        pack.write_bytes(plistlib.dumps(data, fmt=plistlib.FMT_BINARY))
        clang = ["xcrun", "clang", "-arch", "arm64", "-mmacosx-version-min=12.0",
                 "-fobjc-arc", "-fvisibility=hidden", "-Wall", "-Wextra", "-Werror", "-O2"]
        baker = Path(temp) / "BakeArt"
        subprocess.run(clang + [HERE / "BakeArt.m", "-framework", "Foundation", "-framework", "ImageIO",
                                "-framework", "CoreGraphics", "-o", baker], check=True)
        subprocess.run([baker, pack], check=True)
        subprocess.run(clang + ["-bundle", HERE / "PetArt.m", HERE / "PetMenu.m", HERE / "MacPet.m",
                        "-framework", "Cocoa", "-framework", "QuartzCore",
                        "-framework", "CoreText", "-framework", "CoreGraphics",
                        "-o", contents / "MacOS" / NAME], check=True)
        subprocess.run(["codesign", "--force", "--sign", "-", bundle], check=True)
        # macOS caches executable signatures by inode. Replace each file with a
        # fresh inode even when rebuilding a bundle that was loaded previously.
        for source in bundle.rglob("*"):
            if source.is_file():
                target = dest / source.relative_to(bundle)
                target.parent.mkdir(parents=True, exist_ok=True)
                tmp = target.with_name(target.name + ".new")
                shutil.copy2(source, tmp)
                tmp.replace(target)
    subprocess.run(["codesign", "--verify", "--strict", dest], check=True)
    print(f"{dest.name} (Apple Silicon), {len(data['images'])} frames")


if __name__ == "__main__":
    main()
