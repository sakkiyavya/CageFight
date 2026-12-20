"""Measure a TTSDK new-format export and optionally check its local remote bundle set."""
import argparse
import hashlib
import json
import re
import shutil
import sys
import tempfile
from pathlib import Path
from urllib.parse import urlsplit


MIB = 1024 * 1024
SYMBOLS = "webgl.symbols.json"


def measure(root, bundles, budget):
    root = root.resolve(strict=True)
    game = json.loads((root / "game.json").read_text(encoding="utf-8-sig"))
    script = (root / "game.js").read_text(encoding="utf-8-sig")
    sizes = {p: p.stat().st_size for p in root.rglob("*") if p.is_file()}
    total = sum(sizes.values())
    print(f"Export: {total:,} bytes ({total / MIB:.2f} MiB)")
    if root / SYMBOLS in sizes:
        print(f"Included {SYMBOLS}: {sizes[root / SYMBOLS]:,} bytes. "
              "Use --stage-release NEW_DIR to keep symbols outside the player.")
    roots = []
    main = total
    for part in game["subpackages"]:
        folder = root / part["root"]
        if root not in folder.resolve().parents or ".." in folder.parts or not folder.is_dir():
            raise ValueError(f"Missing subpackage: {folder}")
        if any(folder == other or folder in other.parents or other in folder.parents for other in roots):
            raise ValueError(f"Overlapping subpackage: {folder}")
        roots.append(folder)
        size = sum(n for p, n in sizes.items() if folder in p.parents)
        main -= size
        print(f"  {part['root']}: {size / MIB:.2f} MiB")
        if not size or size > 20 * MIB:
            raise ValueError(f"Empty or exceeds local 20 MiB subpackage target: {folder}")
    print(f"  Main (outside subpackages): {main:,} bytes ({main / MIB:.2f} MiB)")
    if main > 4 * MIB:
        raise ValueError("Exceeds 4 MiB main package target")

    # A small export with the entire data file on a CDN is a different startup strategy.
    for kind, folder in (("DATA", "data-package"), ("CODE", "wasmcode")):
        tag = re.search(rf"{kind}_FILE_MD5:\s*['\"]([0-9a-fA-F]+)['\"]", script)
        files = list((root / folder).glob("*.br"))
        if not tag or len(files) != 1 or not files[0].name.startswith(tag[1] + ".") or not sizes[files[0]]:
            raise ValueError(f"Expected one local Brotli file matching game.js under {folder}")
        # TTSDK 6.7.3 uses the middle 16 hex digits of the compressed file's MD5.
        digest = hashlib.md5(files[0].read_bytes(), usedforsecurity=False).hexdigest()
        if tag[1].lower() not in (digest[8:24], digest):
            raise ValueError(f"{kind} content differs from the game.js checksum")
        if kind == "DATA":
            length = re.search(r"DATA_FILE_SIZE:\s*['\"]?(\d+)", script)
            if not length or int(length[1]) != sizes[files[0]]:
                raise ValueError("Data file size disagrees with game.js")

    if bundles is not None:
        catalog = root / "StreamingAssets/aa/catalog.json"
        data = json.loads(catalog.read_text(encoding="utf-8-sig"))
        urls = [urlsplit(i) for i in data["m_InternalIds"] if i.endswith(".bundle")]
        if not urls or any(u.scheme != "https" or not u.netloc for u in urls):
            raise ValueError("Expected remote HTTPS bundles in the Addressables catalog")
        names = {Path(u.path).name for u in urls}
        missing = [n for n in sorted(names) if not (bundles / n).is_file() or not (bundles / n).stat().st_size]
        if missing:
            raise ValueError(f"{len(missing)} missing or empty bundles, including {missing[:3]}")
        remote = sum((bundles / name).stat().st_size for name in names)
        print(f"Addressables: {len(names)} remote bundles present locally ({remote / MIB:.2f} MiB, outside player)")

    if total > budget * MIB:
        raise ValueError(f"Exceeds project target of {budget:g} MiB by {(total / MIB - budget):.2f} MiB")
    print(f"Within project target of {budget:g} MiB. Verify platform limits in the Douyin IDE.")


def stage_release(root, destination, bundles, budget):
    """Validate a fresh copy. Never edit the SDK export or replace an earlier release."""
    root = root.resolve(strict=True)
    destination = destination.resolve()
    if destination.exists() or root in destination.parents:
        raise ValueError("Choose a new release directory outside the export")
    symbols = root / SYMBOLS
    if symbols.is_file():
        for script in root.rglob("*.js"):
            if b".symbols.json" in script.read_bytes():
                raise ValueError(f"{script.name} references symbols; check this export manually")

    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=destination.parent) as temp:
        staging = Path(temp) / "release"
        player = staging / "tt-minigame"

        def skip_ide_cache(folder, names):
            return {".dy-game-cache"} if Path(folder) == root else set()

        shutil.copytree(root, player, ignore=skip_ide_cache)
        if symbols.is_file():
            archive = staging / "Symbols"
            archive.mkdir()
            (player / SYMBOLS).rename(archive / SYMBOLS)
            print(f"Archived {SYMBOLS} outside tt-minigame: {symbols.stat().st_size:,} bytes")
        measure(player, bundles, budget)
        # Keep the matching player and symbol fingerprints out of the IDE import directory.
        entries = []
        for path in sorted(staging.rglob("*")):
            if not path.is_file():
                continue
            digest = hashlib.sha256(path.read_bytes()).hexdigest()
            original = root / (SYMBOLS if path == staging / "Symbols" / SYMBOLS else path.relative_to(player))
            if hashlib.sha256(original.read_bytes()).hexdigest() != digest:
                raise ValueError(f"Staging copy mismatch: {path}")
            entries.append(f"{digest}  {path.relative_to(staging).as_posix()}")
        (staging / "SHA256SUMS").write_text("\n".join(entries) + "\n", encoding="utf-8")
        staging.rename(destination)
    print(f"Validated player: {destination / 'tt-minigame'}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export", type=Path, help="tt-minigame directory")
    parser.add_argument("--bundles", type=Path, help="WebGL remote bundle build directory")
    parser.add_argument("--stage-release", type=Path, metavar="NEW_DIR",
                        help="Check a new release copy with separate Unity symbols and no IDE cache")
    parser.add_argument("--budget-mib", type=float, default=27, help="Local size target, default 27 MiB")
    args = parser.parse_args()
    try:
        if args.stage_release is None:
            measure(args.export, args.bundles, args.budget_mib)
        else:
            stage_release(args.export, args.stage_release, args.bundles, args.budget_mib)
    except (OSError, ValueError, KeyError) as exc:
        sys.exit(f"FAIL {exc}")
