"""Build the self-contained x64 desktop pet plug-in using MSVC and CMake."""
from pathlib import Path
from tempfile import TemporaryDirectory
import shutil
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT))
sys.dont_write_bytecode = True
from Tools.MacPet.build import artwork


def resources(folder):
    data = artwork()
    blobs = list(data["images"])
    ids = {name.split("/")[-1]: i for name, i in data["parts"].items()}
    for key in ("island", "panel", "primary", "secondary", "selected", "Bold", "SemiBold"):
        ids[key] = len(blobs)
        blobs.append(data[key])
    with (folder / "Pet.rc").open("w", encoding="ascii") as rc:
        for i, blob in enumerate(blobs):
            filename = f"frame{i}.bin"
            (folder / filename).write_bytes(blob)
            print(f'{100+i} RCDATA "{filename}"', file=rc)
    with (folder / "Frames.h").open("w", encoding="ascii") as out:
        print("#pragma once\nnamespace Frames {", file=out)
        for key, i in ids.items():
            print(f"constexpr int {key} = {i};", file=out)
        for key in ("idlePeriod", "hitTime", "slashBegin", "slashEnd"):
            print(f"constexpr double {key} = {data[key]};", file=out)
        acorn = data["Acorn"]
        print(f"constexpr double targetPeriod = {acorn['idlePeriod']};", file=out)
        for key, kind in (("times", "double"), ("frames", "int")):
            values = ", ".join(map(str, acorn[key]))
            print(f"constexpr {kind} {key}[] = {{{values}}};", file=out)
        print("}", file=out)


def main():
    dest = ROOT / "Assets/Plugins/CatQuestWindowsPet.dll"
    cache = ROOT / "Library/WindowsPetBuild"
    cache.mkdir(exist_ok=True, parents=True)
    with TemporaryDirectory(dir=cache) as temp:
        folder = Path(temp)
        resources(folder)
        subprocess.run(["cmake", "-S", HERE, "-B", folder, "-A", "x64"], check=True)
        subprocess.run(["cmake", "--build", folder, "--config", "Release"], check=True)
        subprocess.run([folder / "Release/PetTests.exe"], cwd=folder, check=True)
        shutil.copyfile(folder / "Release" / dest.name, dest)
        print(dest)


if __name__ == "__main__":
    main()
