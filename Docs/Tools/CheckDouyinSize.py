"""Measure a TTSDK new-format export and optionally check its local remote bundle set."""
import argparse
import json
import re
import sys
from pathlib import Path
from urllib.parse import urlsplit


MIB = 1024 * 1024


def measure(root, bundles, budget):
    game = json.loads((root / "game.json").read_text(encoding="utf-8-sig"))
    script = (root / "game.js").read_text(encoding="utf-8-sig")
    sizes = {p: p.stat().st_size for p in root.rglob("*") if p.is_file()}
    total = sum(sizes.values())
    print(f"Export: {total:,} bytes ({total / MIB:.2f} MiB)")
    for part in game["subpackages"]:
        folder = root / part["root"]
        if not folder.is_dir():
            raise ValueError(f"Missing subpackage: {folder}")
        size = sum(n for p, n in sizes.items() if folder in p.parents)
        print(f"  {part['root']}: {size / MIB:.2f} MiB")

    # A small export with the entire data file on a CDN is a different startup strategy.
    for kind, folder in (("DATA", "data-package"), ("CODE", "wasmcode")):
        tag = re.search(rf"{kind}_FILE_MD5:\s*['\"]([0-9a-fA-F]+)['\"]", script)
        files = list((root / folder).glob("*.br"))
        if not tag or len(files) != 1 or not files[0].name.startswith(tag[1] + ".") or not sizes[files[0]]:
            raise ValueError(f"Expected one local Brotli file matching game.js under {folder}")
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
        print(f"Addressables: {len(names)} remote bundles present locally")

    if total > budget * MIB:
        raise ValueError(f"Exceeds project target of {budget:g} MiB by {(total / MIB - budget):.2f} MiB")
    print(f"Within project target of {budget:g} MiB. Verify platform limits in the Douyin IDE.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export", type=Path, help="tt-minigame directory")
    parser.add_argument("--bundles", type=Path, help="WebGL remote bundle build directory")
    parser.add_argument("--budget-mib", type=float, default=27, help="Local size target, default 27 MiB")
    args = parser.parse_args()
    try:
        measure(args.export, args.bundles, args.budget_mib)
    except (OSError, ValueError, KeyError) as exc:
        sys.exit(f"FAIL {exc}")
