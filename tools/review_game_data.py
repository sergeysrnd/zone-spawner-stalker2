"""Compare a local game installation with the catalog's verified data sources."""

import argparse
import hashlib
import json
import pathlib
import subprocess


ROOT = pathlib.Path(__file__).resolve().parents[1]


def metadata(name):
    return json.loads((ROOT / name).read_text(encoding="utf-8-sig"))


def check(label, actual, expected):
    same = actual.lower() == expected.lower()
    print(f"{'MATCH' if same else 'CHANGED'}  {label}: {actual}")
    return same


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game-root", type=pathlib.Path, required=True)
    parser.add_argument("--repak", type=pathlib.Path, required=True)
    args = parser.parse_args()

    catalog = metadata("catalog-info.json")
    actors = metadata("actors-info.json")
    locations = metadata("locations-info.json")
    builds = {catalog["steamBuild"]: catalog["gameExeSHA256"], **catalog.get("previousGameBuilds", {})}

    exe = args.game_root / "Stalker2/Binaries/Win64/Stalker2-Win64-Shipping.exe"
    with exe.open("rb") as source:
        exe_hash = hashlib.file_digest(source, "sha256").hexdigest()
    build = next((name for name, expected in builds.items() if expected.lower() == exe_hash), None)
    print(f"Steam build: {build or 'unverified executable'} ({exe_hash})")

    prototypes = {
        "ItemPrototypes.cfg.bin": catalog["prototypeSHA256"],
        "EffectPrototypes.cfg.bin": catalog["effectPrototypesSHA256"],
        "WeaponData/WeaponGeneralSetupPrototypes.cfg.bin": catalog["weaponGeneralSetupSHA256"],
        "NPCPrototypes.cfg.bin": actors["NPCSHA256"],
        "ObjPrototypes.cfg.bin": actors["ObjSHA256"],
        "FastTravelLocationPrototypes.cfg.bin": locations["prototypeSHA256"]["FastTravelLocationPrototypes"],
    }
    pak = args.game_root / "Stalker2/Content/Paks/pakchunk0-Windows.pak"

    def pak_hash(entry):
        data = subprocess.check_output([str(args.repak.resolve()), "get", str(pak), entry])
        return hashlib.sha256(data).hexdigest()

    results = [check(name, pak_hash("Stalker2/Content/GameLite/GameData/" + name), expected)
               for name, expected in prototypes.items()]
    localization = pak_hash("Stalker2/Content/Localization/Game/ru/Game.locres")
    if build == catalog["steamBuild"] and "localizationSHA256" in catalog:
        results.append(check("Russian Game.locres", localization, catalog["localizationSHA256"]))
    else:
        print(f"Russian Game.locres SHA-256: {localization} (review localized names if the file differs)")

    if not build or not all(results):
        print("Review the changed game files before approving this build for installation.")
        return 1
    print("Static game data checks passed. Live game commands still require gameplay testing.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
