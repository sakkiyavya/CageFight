"""Full audit uses the sibling UI checkout. Use --published-ui-only for game-only checkouts."""
import argparse
from collections import Counter
import json
from pathlib import Path
import re
import struct
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT.parent / "UI"
assets = ROOT / "Assets"
errors = []
counts = Counter()


def check(condition, *message):
    if not condition:
        errors.append(" ".join(map(str, message)))


def read(path):
    return path.read_text(encoding="utf-8-sig")


def guid(path):
    match = re.search(r"^guid: (\w+)", read(Path(str(path) + ".meta")), re.M)
    return match[1] if match else None


def entries(group):
    data = read(assets / "AddressableAssetsData/AssetGroups" / (group + ".asset"))
    result = {}
    for section in data.split("  - m_GUID: ")[1:]:
        key = section.splitlines()[0]
        check(key not in result, "Duplicate registration", group, key)
        result[key] = section.splitlines()
    return result


def check_entry(path, catalog, address, label):
    lines = [line.strip() for line in catalog.get(guid(path), [])]
    check("m_Address: " + address in lines and "- " + label in lines,
          "Missing registration, address or label", path, address, label)


def check_packages(published_only=False):
    if published_only:
        print("Partial UI audit: published packages only. UI source references were not checked.")
        names = [p.name.removesuffix("_fui.bytes") for p in (assets / "FairyGUI").glob("*_fui.bytes")]
        check(names, "No published FairyGUI packages")
        check_published_packages(names)
        counts["Published UI packages"] = len(names)
        return
    if not (UI / "settings/PackageGroup.json").is_file():
        check(False, "Missing sibling UI checkout:", UI, "(--published-ui-only skips source checks)")
        return
    groups = json.loads(read(UI / "settings/PackageGroup.json"))
    ids = [key for group in groups for key in group["pkgs"]]
    packages = {}
    components = []
    package_names = []
    for path in (UI / "assets").glob("*/package.xml"):
        folder = path.parent
        package_names.append(folder.name)
        doc = ET.parse(path).getroot()
        key = doc.attrib["id"]
        check(key not in packages, "Duplicate package ID", key)
        items = packages[key] = set()
        for resource in doc.find("resources"):
            item = resource.attrib["id"]
            check(item not in items, "Duplicate resource ID", path, item)
            items.add(item)
            file = folder / resource.get("path", "/").strip("/") / resource.attrib["name"]
            check(file.is_file(), "Missing source", file)
            if resource.tag == "component":
                components.append((key, file))
            counts["UI items"] += 1
    check_published_packages(package_names)
    check(Counter(ids) == Counter(packages.keys()), "Each UI package must be grouped exactly once")
    for key, file in components:
        for node in ET.parse(file).iter():
            if "src" not in node.attrib:
                continue
            other = node.get("pkg", key)
            check(node.get("src") in packages.get(other, ()), "Broken src", file, other, node.get("src"))
            counts["Component references"] += 1
    counts.update({"UI groups": len(groups), "UI packages": len(packages), "UI components": len(components)})


def check_published_packages(names):
    published = assets / "FairyGUI"
    catalog = entries("Remote FairyGUI")
    for name in names:
        atlas = list(published.glob(name + "_atlas*.png"))
        check(atlas, "No published atlas", name)
        for file in [published / (name + "_fui.bytes"), *atlas]:
            if not file.is_file():
                check(False, "Missing published asset", file)
                continue
            check_entry(file, catalog, file.relative_to(ROOT).as_posix(), "fgui_" + name)
            counts["Published UI files"] += 1
    # The same remote group hosts the hand-bound race banners and portraits.
    for file in (assets / "RemoteResource/LoadoutDefinitions/Race").glob("*.png"):
        if guid(file) in catalog:
            check_entry(file, catalog, file.stem, "RaceSelectionArt")
            counts["Race artwork"] += 1
    check(counts["Published UI files"] + counts["Race artwork"] == len(catalog), "Unmatched UI catalog entries")


def check_packing():
    root = assets / "AddressableAssetsData"
    groups = root / "AssetGroups"
    declared = re.findall(r"^    - (pack_\w+)$", read(root / "AddressableAssetSettings.asset"), re.M)
    used, addresses, starter = set(), set(), set()
    for group in groups.glob("*.asset"):
        packed = False
        for key, lines in entries(group.stem).items():
            address = next((s.strip()[11:] for s in lines if s.startswith("    m_Address: ")), "")
            addresses.add(address)
            labels = [s[6:] for s in lines if s.startswith("    - pack_")]
            if not labels:
                continue
            packed = True
            check(len(labels) == 1 and "    - StartupPreload" not in lines,
                  "Conflicting delivery labels", group.stem, key)
            used.update(labels)
            if "pack_starter" in labels:
                starter.add(address)
            counts["Packed assets"] += 1
        if packed:
            schema = groups / "Schemas" / (group.stem + "_BundledAssetGroupSchema.asset")
            check("  m_BundleMode: 2" in read(schema).splitlines(), "Expected packing by label", group.stem)
            counts["Groups packed by label"] += 1
    check(Counter(declared) == Counter(used), "Missing, duplicate or unused pack labels", set(declared) ^ used)
    check(not used & addresses, "Pack labels shadow addresses", used & addresses)
    expected = {"Mouse engineer-1", "Crowbar Magic", "Crowbar Relic", "Healing Circle Icon",
                "Healing Circle Spell", "Brick Slam Icon", "Brick Slam Spell"}
    check(starter == expected, "Review first battle bundle contents", starter ^ expected)
    counts["Pack labels"] = len(used)


def check_deferred_art():
    ui = entries("Remote Magic and UI animation picture")
    remote = assets / "RemoteResource"
    names = {"Bookmark", "BookmarkSelected", "Cover", "Floor", "Nameplate", "Tome"}
    for name in names:
        path = remote / "BookTheatre" / (name + ".png")
        check_entry(path, ui, "BookTheatre/" + name, "book_theatre")
        check(not (assets / "Resources/FairyGUI/BookTheatre" / path.name).exists(),
              "Book texture also in player", name)
    book = [guid for guid, lines in ui.items() if "    - book_theatre" in lines]
    check(len(book) == len(names), "Unexpected book_theatre label contents")
    counts["Book textures on demand"] = len(book)
    for name in ("Buff", "Engineer", "Spell"):
        check(not (assets / "Resources/FairyGUI/BookCards" / (name + ".png")).exists(),
              "Unused book card back in player", name)

    group = entries("Remote Engineers and spells")
    art = remote / "EngineerWeaponArt"
    weapons = remote / "EngineerWeapons"
    preview = art / "EngineerWeaponPreview.asset"
    battle = weapons / "UniversalEngineerWeaponSettings.asset"
    check_entry(preview, group, "EngineerWeaponPreview", "StartupPreload")
    check_entry(battle, group, "UniversalEngineerWeaponSettings", "pack_weapon_battle")
    check(not (assets / "Resources" / battle.name).exists(), "Weapon configuration back in player")
    icons = list((art / "Preview").glob("*.png"))
    icons += [weapons / "StarterCannon" / f"Cannon{part}.png" for part in ("Body", "Barrel")]
    refs = set(re.findall(r"fileID: 2800000, guid: (\w+)", read(preview)))
    check(refs == {guid(p) for p in icons}, "Weapon preview textures and shared bundle disagree")
    for path in icons:
        check_entry(path, group, "EngineerPreview/" + path.stem, "StartupPreload")
    counts["Shared weapon previews"] = len(icons)


def check_stages():
    catalog = entries("StageConfig")
    troops = {guid(p) for p in (assets / "RemoteResource/TroopDefinitions").rglob("*.asset")}
    seen = set()
    for path in (assets / "RemoteResource/Stages").glob("Stage*.asset"):
        if guid(path) not in catalog:
            counts["Not in release catalog"] += 1
            continue
        text = read(path)
        fields = dict(re.findall(r"^  (\w+):[ \t]*(.*)$", text, re.M))
        stage = int(fields["stageId"])
        kind = int(fields["stageType"])
        check(stage not in seen and path.stem == "Stage" + str(stage), "Stage ID mismatch", path)
        seen.add(stage)
        check_entry(path, catalog, path.stem, "StartupPreload")
        teams = text.split("  - teamId: ")[1:]
        check(teams, "No enemy team", path)
        for team in teams:
            refs = re.findall(r"^    - troop: .*?guid: (\w+)", team, re.M)
            check(refs and len(refs) == len(set(refs)) and set(refs) <= troops,
                  "Missing, unknown or duplicate troop", path, team.splitlines()[0])
        if kind == 1:
            check(fields["attackTimeLimit"] == "1200", "Attack timer", path)
        elif kind == 2:
            check(fields.get("bossPrefabKey"), "No boss", path)
        for name in ("GoldBars", "Diamonds"):
            master = int(fields["victory" + name])
            normal = int(fields["normalVictory" + name]) if fields.get("customNormalReward") == "1" else master // 2
            check(0 <= normal <= master, "Inconsistent rewards", path, name)
            counts["Normal " + name] += normal
            counts["Master supplement " + name] += master - normal
        counts[("Defense", "Attack", "Boss")[kind]] += 1
    check(len(catalog) == len(seen), "Catalog entries without unique local stages")
    for start in (1, 1001):
        end = max(n for n in seen if start <= n < start + 1000)
        check(set(range(start, end + 1)) <= seen, "Campaign has gaps", start, end)
    counts["Release stages"] = len(seen)


def check_gifts():
    catalog = read(assets / "Resources/Shop/ShopGiftPackCatalog.asset")
    offers = catalog.partition("\n  offers:\n")[2].split("\n  artworkPresets:")[0]
    rows = re.split(r"^  - visible: ", offers, flags=re.M)[1:]
    check(rows, "No gift offers found")
    once, daily = set(), set()
    key_rewards = []
    for index, row in enumerate(rows, 1):
        if row.splitlines()[0].strip() == "0":
            continue
        fields = dict(re.findall(r"^    (\w+):[ \t]*(.*)$", row, re.M))
        payment = fields["payment"]
        # ShopGiftPackCatalog.Offer.RequiresOneTimeClaim and IsDailyVideo
        adventure = fields["rowId"] in ("", "adventure")
        milestone = fields["unlockCondition"] == "1"
        required = adventure or milestone or payment == "3"  # Free
        daily_video = payment == "4"  # DailyVideo
        claim = fields["oneTimeClaimId"].strip()
        check(not required or claim, "Missing one-time claim ID on offer", index)
        if claim and (required or not daily_video):
            check(claim not in once, "Duplicate one-time claim ID", claim)
            once.add(claim)
        if milestone:
            check(int(fields["requiredVideoCount"]) > 0, "Invalid milestone", index)
        if fields["rowId"] == "video" and fields["artwork"] in ("12", "13"):  # BrassKey, CrystalKey
            check(daily_video and fields["dailyClaimLimit"] == "3", "Invalid key gift daily limit", index)
            key_rewards.append((fields["artwork"], int(fields["brassKeys"]), int(fields["crystalKeys"])))
        if daily_video:
            key = fields["dailyClaimId"].strip()
            check(key and key not in daily, "Missing or duplicate daily claim ID on offer", index)
            check(int(fields["dailyClaimLimit"]) > 0, "Invalid daily video limit", index)
            check(fields.get("videosPerClaim", "1") == "1", "Multiple videos per reward", index)
            daily.add(key)
        counts["Adventure packs"] += int(adventure)
        counts["Video milestones"] += int(milestone)
    check(sorted(key_rewards) == [("12", 1, 0), ("13", 0, 1)], "Expected one matching key per video offer")
    counts["One-time gift IDs"] = len(once)
    counts["Daily video gift IDs"] = len(daily)


def check_textures():
    for root in ("FairyGUI", "RemoteResource", "Resources", "Resource"):
        for path in (assets / root).rglob("*.png"):
            with path.open("rb") as source:
                header = source.read(24)
            w, h = struct.unpack(">II", header[16:])
            counts["Unity PNGs"] += 1
            if max(w, h) <= 4096:
                continue
            counts["Oversized source PNGs"] += 1
            meta = read(Path(str(path) + ".meta"))
            web = meta.partition("buildTarget: WebGL")[2].split("buildTarget:")[0]
            limit = re.search(r"maxTextureSize: (\d+)", web)
            check(limit and int(limit[1]) <= 4096 and "overridden: 1" in web and
                  "textureCompression: 0" not in web, "Check WebGL texture settings", path)


def check_troops():
    remote = assets / "RemoteResource"
    addresses = set()
    for group in (assets / "AddressableAssetsData/AssetGroups").glob("*.asset"):
        addresses.update(re.findall(r"^  - m_GUID: (\w+)", read(group), re.M))
    registries = {}
    for name in ("Prefab", "AnimatorController", "Sprite"):
        table = {}
        for entry in read(remote / (name + "Registry.asset")).split("  - key: ")[1:]:
            key = entry.splitlines()[0]
            check(key not in table, "Duplicate registry key", name, key)
            table[key] = entry
        registries[name] = table
    for path in (remote / "TroopDefinitions").rglob("*.asset"):
        data = dict(re.findall(r"^  (\w+):[ \t]*(.*)$", read(path), re.M))
        if "iconKey" not in data:
            continue
        counts["Troop definitions"] += 1
        check(data["iconKey"], "Missing persisted iconKey", path)
        check(data.get("prefabKey") or (data.get("heroOnly") == "1" and "guid:" in data.get("heroRule", "")),
              "Missing troop prefab or hero rule", path)
        for field, registry in (("iconKey", "Sprite"), ("prefabKey", "Prefab"),
                                ("animatorControllerKey", "AnimatorController"), ("animationSpriteKey", "Sprite")):
            key = data.get(field)
            if not key:
                continue
            entry = registries[registry].get(key, "")
            ref = re.search(r"m_AssetGUID: (\w+)", entry)
            check(ref and ref[1] in addresses, "Missing registered asset", path, field, key)
            if field == "iconKey" and "guid:" in data.get("editorIcon", ""):
                check("sprite: " + data["editorIcon"] in entry, "Icon mismatch", path, key)
            counts["Troop resource keys"] += 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--published-ui-only", action="store_true", help="Skip source UI XML and grouping checks")
    check_packages(parser.parse_args().published_ui_only)
    check_packing()
    check_deferred_art()
    check_stages()
    check_gifts()
    check_textures()
    check_troops()
    print(json.dumps(dict(counts), indent=2))
    for error in errors:
        print("FAIL", error)
    raise SystemExit(int(bool(errors)))

