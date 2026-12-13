"""Build a deterministic, self-contained PopTracker pack from the game's public rules."""
from collections import defaultdict
import argparse
import json
from pathlib import Path
import re
import tempfile
import zipfile

try:
    from PIL import Image, ImageDraw, ImageFont
except ImportError:
    Image = None
import world_map

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / "src/SuikodenRandomizer.Core"
SURVEY = ROOT / "src/SuikodenRandomizer.Unified/ToranSurvey"
VERSION = "1.4.2"
OUTPUT = ROOT / f"artifacts/PopTracker-{VERSION}/StarsOfDestiny-PopTracker.zip"
SITES, ALIASES = world_map.SITES, world_map.ALIASES
NAVY, SLATE, GOLD, WHITE = "#08182e", "#112a47", "#ffcf54", "#eef6ff"


def read(path):
    return path.read_text(encoding="utf-8-sig")


def dump(path, obj):
    path.parent.mkdir(exist_ok=True, parents=True)
    path.write_text(json.dumps(obj, ensure_ascii=False, indent=1) + "\n", encoding="utf-8", newline="\n")


def lua(value):
    if isinstance(value, dict):
        return "{" + ",".join(f"[{lua(k)}]={lua(v)}" for k, v in value.items()) + "}"
    if isinstance(value, (list, tuple)):
        return "{" + ",".join(map(lua, value)) + "}"
    return json.dumps(value, ensure_ascii=False)


def source():
    quoted = lambda row: re.findall(r'"([^"]*)"', row)
    spells = [(int(n), title) for n, title in re.findall(r'\((\d+), "([^"]+)"\)', read(SURVEY / "SealSoulEater.cs"))]
    assert len(spells) == 4 and spells[0][0] == 0
    roster = read(CORE / "CombatCatalog.cs")
    names = quoted(roster.split("string[] Names =")[1].split("};")[0])
    ids = re.findall(r"\d+", roster.split("int[] CombatIds =")[1].split("};")[0])
    fighters = {i: names[int(i)] for i in sorted(ids, key=lambda n: names[int(n)].lower())}
    places = read(SURVEY / "Spoilers/SpoilerCatalog.Data.cs")
    chests = {}
    def add(asset, room, x, y, bank, mask):
        code = f"chest_{bank}_{int(mask, 0)}"
        assert code not in chests
        chests[code] = (asset, int(room), int(x), int(y))
    for bank, mask, asset, room, x, y in re.findall(r'new\((\d+), (0x\w+), "(\w+) · map (\d+) \((\d+), (\d+)\)', places):
        add(asset, room, x, y, bank, mask)
    for row in re.findall(r'new\("(\w+)", (\d+), (\d+), (\d+), (\d+), (\d+), \d+\)', read(CORE / "Discovery/OpenWorldPayoutChest.cs")):
        add(*row)
    add("vc3", "32", "23", "16", "16", "32")
    assert (len(fighters), len(chests)) == (75, 145)
    return spells, fighters, chests


def entrance(asset):
    if asset in ("vad", "vac"):
        return ["gide" if asset == "vad" else "fountain"]
    # Use the main entrance for interior and time-shifted maps.
    asset = ALIASES.get(asset, asset)
    if asset == "vb8":
        return ["kwaba_pass,boat"]
    # The west trail, Elf Village and Northern Checkpoint have walking
    # approaches only on the newer Progressive layouts. Never unlock the chart.
    if asset in ("vc1", "vc4", "vd7"):
        return ["boat", "wide_travel,kwaba_pass"]
    if asset.startswith(("vf", "vg", "vh")) and asset != "vf1":
        return ["airship"]
    if asset in ("vb5", "vb5g", "vf1") or asset.startswith(("vc", "vd", "ve", "vs")):
        return ["boat"]
    if asset.startswith("vb"):
        return ["kwaba_pass"]
    return []


def grid(rows, width, height=None, gap=1):
    return dict(type="itemgrid", rows=rows, item_size=f"{width},{height or width}", item_margin=str(gap))


def column(*children):
    return dict(type="array", orientation="vertical", content=list(children))


def tabs(entries):
    return dict(type="tabbed", tabs=[dict(title=name, content=child) for name, child in entries])


def rows(codes, n):
    return [codes[i:i+n] for i in range(0, len(codes), n)]


def font(size):
    for f in ("C:/Windows/Fonts/seguisb.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default(size=size)


def card(folder, name, label, w, h, state=True, icon=None, *, header=False, second=None):
    if (folder / (name + ".png")).is_file():
        return
    image = Image.new("RGBA", (w, h), NAVY)
    g = ImageDraw.Draw(image)
    g.rounded_rectangle((1, 1, w - 2, h - 2), 5, fill=("#193b53" if state else SLATE) if not header else NAVY)
    accent = GOLD if header else "#60dfbb" if state else "#7087a0"
    g.rounded_rectangle((3, 4, 5, h-5), 1, fill=accent)
    x = 12
    if icon:
        size = min(h-6, 34)
        with Image.open(folder.parent.parent / "art" / (icon + ("" if state else "_off") + ".png")) as src:
            image.alpha_composite(src.convert("RGBA").resize((size, size), Image.Resampling.NEAREST), (9, (h-size)//2))
        x += size + 2
    size = 15 if header else 14
    while size > 10 and g.textlength(label, font=font(size)) > w - x - 7:
        size -= 1
    g.text((x, h//2 if second is None else h//2-9), label, font=font(size), anchor="lm",
           fill=GOLD if header else WHITE if state else "#a8bdd2")
    if second:
        g.text((x, h//2+8), second, font=font(11), anchor="lm", fill="#9cb8ce")
    image.save(folder / (name + ".png"))


def recruit_card(folder, code, name, stage):
    path = folder / (code + "_" + str(stage) + ".png")
    if path.exists():
        return
    bg, ink, text = [
        ("#10253d", "#52708e", "#98b0c8"),
        ("#123c42", "#68efbd", "#eafff5"),
        ("#492338", "#ff8d88", "#ffdedc")
    ][stage]
    im = Image.new("RGBA", (154, 32), NAVY)
    g = ImageDraw.Draw(im)
    g.rounded_rectangle((1, 1, 152, 30), 5, fill=bg)
    if stage == 0:
        g.ellipse((11, 11, 21, 21), outline=ink, width=2)
    elif stage == 1:
        g.line([(9, 16), (14, 21), (23, 11)], fill=ink, width=3)
    else:
        g.line((11, 11, 21, 21), fill=ink, width=3)
        g.line((11, 21, 21, 11), fill=ink, width=3)
    size = 14
    while size > 10 and g.textlength(name, font=font(size)) > 105:
        size -= 1
    # Reserve the right edge for the gold starter mark.
    g.text((30, 15), name, fill=text, anchor="lm", font=font(size))
    im.save(path)


def guardian_card(folder, code, stars, name, color, won):
    path = folder / (code + ("" if won else "_off") + ".png")
    if path.exists():
        return
    im = Image.new("RGBA", (266, 36), NAVY)
    g = ImageDraw.Draw(im)
    g.rounded_rectangle((1, 1, 264, 34), 5, fill="#193b53" if won else SLATE)
    g.polygon([(17, 8), (26, 17), (17, 26), (8, 17)], fill=color if won else NAVY, outline=color)
    g.text((35, 17), f"{stars}   {name}", fill=WHITE if won else "#abc0d7", anchor="lm", font=font(15))
    if won:
        g.text((250, 17), "Cleared", fill="#79f2c7", anchor="rm", font=font(13))
    im.save(path)


def variant(out, key, points, data):
    spells, fighters, chests = data
    folder = out / key
    art = folder / "panels"
    art.mkdir(parents=True, exist_ok=True)
    items, locations, checks, milestone_boss, pages = {}, [], {}, {}, []
    grouped = defaultdict(list)
    watched = {"active", "view", "campaign", "here", "key_count", "soul_level", "boss_count",
               "fighter_count", "chest_count", "keeper_count", "boat", "airship", "kwaba_pass", "wide_travel", "wind_rune_core",
               "field_count", "living_count", "lost_count", "permadeath", "guardian_count", "travel_mode"}
    def item(code, name, img, off=None, active=False, fixed=False):
        assert code not in items, code
        entry = dict(name=name, codes=code, type="static" if fixed else "toggle", img=img)
        if not fixed:
            entry.update(initial_active_state=active, disabled_img=off or img, disabled_img_mods="none")
        items[code] = entry
        return code
    def icon(code, name, pic):
        return item(code, name, f"art/{pic}.png", f"art/{pic}_off.png")
    def panel(code, name, label, w, h, pic=None, fixed=False, second=None, disabled_label=None):
        for active in ([True] if fixed else [True, False]):
            text = label if active or disabled_label is None else disabled_label
            card(art, code if active else code+"_off", text, w, h, active, pic, header=fixed, second=second)
        return item(code, name, f"panels/{code}.png", f"panels/{code}_off.png", fixed=fixed)
    def section(asset, title, access, code, optional=None):
        title = title.replace("/", "·")
        loc = SITES[asset]
        path = "@" + loc + "/" + title
        assert path not in checks
        checks[path] = code
        obj = dict(name=title, item_count=1)
        if access:
            obj["access_rules"] = access
        if optional:
            obj["visibility_rules"] = [optional]
        grouped[asset].append(obj)
    collection = {f"seal{i}": f"{i}-star seal" for i in range(1, 8)}
    for code, label in collection.items():
        icon(code, label, code)
        watched.add(code)
    milestones = (
        ("ruins", "Defeat the ruins boss", "vb5", True, ["boat"]),
        ("fountain", "Present the seven seals", "va1", False, [",".join(collection)]),
        ("gide", "Defeat Ain Gide", "va1", True, ["fountain"]),
        ("hydra", "Defeat the Golden Hydra", "va1", True, ["gide"]),
    )
    for code, title, place, boss, rule in milestones:
        panel(code, title + "  |  " + SITES[place], title, 300, 33, "boss" if boss else "crown")
        section(place, title, rule, code)
        milestone_boss[code] = boss
        watched.add(code)
    item("fortress_available", "Fortress guardian available", "art/boss.png")
    section("vb8", "Defeat the fortress guardian", entrance("vb8"), "fortress_defeated", "fortress_available")
    watched.update(("fortress_available", "fortress_defeated"))
    for i, name in fighters.items():
        code = "fighter_" + i
        stages = []
        for stage, label in enumerate(("Not recruited", "Recruited", "Fallen")):
            recruit_card(art, code, name, stage)
            stages.append(dict(name=name + " / " + label, img=f"panels/{code}_{stage}.png",
                               codes=f"state_{stage}_{i}", inherit_codes=False))
        items[code] = dict(name=name, type="progressive", codes=code, allow_disabled=False,
                           initial_stage_idx=0, loop=True, stages=stages)
        watched.update([code, "lost_"+i, "starter_"+i, "recruit_"+i])
    areas = {}
    for asset in SITES:
        group = [asset] + [a for a, target in ALIASES.items() if target == asset]
        areas[asset] = group
        item("show_"+asset, SITES[asset], "art/map.png", active=True)
        for a in group:
            watched.update([f"{prefix}_{a}" for prefix in ("seen", "recruit_total", "recruit_done")])
        for i in range(1, 5):
            flag = f"offer_{asset}_{i}"
            item(flag, "Recruitment", "art/fighter.png")
            section(asset, "Recruit " + str(i) if i < 4 else "Other recruits", entrance(asset), flag, flag)
    rewards = []
    for code, (asset, room, x, y) in sorted(chests.items(), key=lambda it: it[1]):
        site = ALIASES.get(asset, asset)
        room_label = ("Village of the Past · " if asset in ("vi1", "vi2") else "Palace · " if asset == "vad" else "")
        title = f"{room_label}Room {room}   ({x}, {y})"
        section(site, title, entrance(asset), code)
        detail = code.replace("chest_", "reward_")
        watched.update([code, detail])
        rewards.append((detail, f"{SITES[site]} · {title}"))
    for asset, sections in grouped.items():
        x, y = points[asset]
        locations.append(dict(name=SITES[asset], sections=sections, visibility_rules=["show_"+asset],
                              map_locations=[dict(map="Toran", x=x, y=y)]))
    icon("kwaba_pass", "Kwaba Pass", "lock")
    item("wide_travel", "Walking routes via Great Forest and Garan", "art/map.png")
    for code, pic, title in (("boat", "boat", "Boat License / boat access"), ("airship", "airship", "Airship access"),
                             ("online", "connected", "Live game connection")):
        icon(code, title, pic)
    totals = {"key_count": ("Seals", "seal1"), "soul_level": ("Soul Eater", "soul"),
              "boss_count": ("Battles", "boss"), "chest_count": ("Chests", "chest"),
              "fighter_count": ("Recruits", "fighter"), "keeper_count": ("Keepers", "crown")}
    for code, (label, pic) in totals.items():
        picfile = art / (code+".png")
        if not picfile.is_file():
            im = Image.new("RGBA", (66,66), SLATE)
            g = ImageDraw.Draw(im)
            g.text((33,7), label, font=font(10 if code == "soul_level" else 11), anchor="mm", fill="#c9ddef")
            with Image.open(out/"art"/(pic+".png")) as src:
                im.alpha_composite(src.convert("RGBA").resize((30,30), Image.Resampling.NEAREST), (18,15))
            im.save(picfile)
        item(code, label, "panels/"+code+".png", fixed=True)
    if not (art/"legend.png").is_file():
        legend = Image.new("RGBA",(210,53),NAVY)
        g = ImageDraw.Draw(legend)
        for i,(color,text) in enumerate([("#30e453","Available"),("#e65b45","Locked"),("#fac741","Mixed"),("#8d9397","Cleared")]):
            x,y = 11+100*(i%2), 9+22*(i//2)
            g.rectangle((x,y,x+8,y+8),fill=color)
            g.text((x+16,y+4),text,font=font(12),fill=WHITE,anchor="lm")
        legend.save(art/"legend.png")
    item("legend","Location colors","panels/legend.png",fixed=True)
    display = "SEVEN SEALS"
    panel("heading", display, "STARS OF DESTINY", 210, 50, "crown", True, display)
    panel("link", "Game connection", "", 210, 25, fixed=True)
    panel("where", "Current location", "", 210, 25, fixed=True)
    panel("progress", "Totals", "PROGRESS", 210, 28, fixed=True)
    panel("travel", "Travel", "TRAVEL  /  LINK", 210, 28, fixed=True)
    panel("collection", display, "STAR SEALS", 210, 28, fixed=True)
    panel("roster_line", "Current roster", "", 210, 26, fixed=True)
    panel("travel_line", "Current travel access", "", 210, 24, fixed=True)
    panel("permadeath", "Permanent losses", "Permadeath on", 186, 32, "fighter", disabled_label="Permadeath off")
    for code, label in (("joined_total", "Recruited including starters"), ("field_total", "Found after the start"),
                        ("living_total", "Living recruits"), ("fallen_total", "Permanently lost")):
        panel(code, label, "", 192, 34, fixed=True)
    panel("roster_help", "Recruitment markers", "Circle   Unrecruited       Check   Recruited       X   Fallen       S   Starter", 584, 32, fixed=True)
    main_items = list(collection)
    hud = column(grid([["heading"]],210,50),grid([["link"],["where"]],210,25),
                 grid([["collection"]],210,28),grid(rows(main_items,4),48),
                 grid([["travel"]],210,28),grid([["kwaba_pass","boat","airship","online"]],46),
                 grid([["travel_line"]],210,24), grid([["progress"]],210,28),grid(rows(list(totals),3),66),
                 grid([["roster_line"]],210,26),grid([["legend"]],210,53))
    atlas = dict(type="dock", content=[dict(hud, dock="left"), dict(type="map", maps=["Toran"])])
    pages.append(("World", atlas))
    colors = re.findall(r'\("([A-Za-z]+)", 0x([0-9a-f]{6})\)', read(SURVEY / "ToranEncounterPlan.cs"))
    assert len(colors) == 7
    panel("guard_title", "Seal guardians", "", 266, 32, fixed=True)
    panel("finale_title", "Finale", "FINALE", 300, 32, fixed=True)
    panel("route_title", "Travel", "", 300, 32, fixed=True)
    for i, (name, color) in enumerate(colors, 1):
        code = "guard_" + str(i)
        for won in (False, True):
            guardian_card(art, code, i, name, "#" + color, won)
        item(code, name + " guardian", "panels/"+code+"_off.png", fixed=True)
    for key_id, name, pic in (("pass", "Kwaba Pass", "lock"), ("boat", "Boat License", "boat"),
                              ("core", "Wind Rune Core", "airship")):
        code = "route_" + key_id
        for unlocked in (False, True):
            card(art, code if unlocked else code+"_off", name, 300, 33, unlocked, pic)
        item(code, name, "panels/"+code+"_off.png", fixed=True)
    for active in (False, True):
        card(art, "route_flight" if active else "route_flight_off", "Airship access", 300, 33, active, "airship")
    left = column(grid([["guard_title"]],266,32), grid([[f"guard_{i}"] for i in range(1,8)],266,36))
    right = column(grid([["route_title"]],300,32), grid([["route_pass"],["route_boat"],["route_core"]],300,33),
                   grid([["finale_title"]],300,32),grid([[m] for m in milestone_boss],300,33))
    panel("soul_title", "Soul Eater", "", 574, 30, fixed=True)
    spell_codes = []
    for i, (needed, title) in enumerate(spells, 1):
        code = f"soul_{i}"
        for unlocked in (False, True):
            caption = title if unlocked else f"{title}   /   {needed} seals"
            card(art, code if unlocked else code+"_off", caption, 280, 32, unlocked, "soul")
        item(code, title, "panels/"+code+"_off.png", fixed=True)
        spell_codes.append(code)
    finale = column(grid([main_items],52),dict(type="array",orientation="horizontal",content=[left,right]),
                    grid([["soul_title"]],574,30),grid(rows(spell_codes,2),280,32))
    roster = column(grid([["joined_total", "field_total", "living_total", "fallen_total"]],192,34),
                    dict(type="array",orientation="horizontal",content=[grid([["permadeath"]],186,32),
                         grid([["roster_help"]],584,32)]),
                    grid(rows(["fighter_"+i for i in fighters],5),154,32))
    pages += [("Finale", finale), ("Recruits", roster)]
    pages_dev, details = [], {}
    for i in range(1,8):
        watched.add(f"seal_location_{i}")
    rewards = [(f"seal_location_{i}", f"Seal {i}") for i in range(1,8)] + rewards
    for label, content in (("Loot", rewards), ("Heroes", [("recruit_"+i, n) for i,n in fighters.items()])):
        for page, batch in enumerate(rows(content, 30)):
            cells = []
            for variable, title in batch:
                code = "detail_" + variable
                panel(code, title, title, 316, 50, fixed=True, second="")
                details[code] = variable
                cells.append(code)
            pages_dev.append((f"{label} {page+1}", grid(rows(cells, 3),316,50)))
    pages.append(("Developer", tabs(pages_dev)))
    hud_cast = column(grid([["heading"]],210,50),grid(rows(main_items,4),48),grid(rows(list(totals),3),66),
                      grid([["roster_line"]],210,26),grid([["kwaba_pass","boat","airship","online"]],44),
                      grid([["travel_line"]],210,24))
    layouts = {"tracker_default":dict(tabs(pages), background=NAVY), "tracker_broadcast":dict(hud_cast, background=NAVY)}
    dump(folder / "items.json", list(items.values()))
    dump(folder / "locations.json", locations)
    dump(folder / "layouts.json", layouts)
    data = dict(watch=sorted(watched), checks=checks, areas=areas, names=SITES, keys=main_items, milestone_boss=milestone_boss,
                fighters=list(fighters), spells=[n for n,_ in spells], totals=list(totals), details=details)
    (folder / "data.lua").write_text("SOD = " + lua(data) + "\n", encoding="utf-8", newline="\n")


def build(target):
    target.parent.mkdir(exist_ok=True, parents=True)
    with tempfile.TemporaryDirectory() as tmp:
        out = Path(tmp)
        variants = {"seals":"Seven Seals"}
        dump(out/"manifest.json", dict(name="Stars of Destiny", game_name="Suikoden I HD Remaster",
             package_uid="stars-of-destiny", package_version=VERSION, author="Stars of Destiny",
             min_poptracker_version="0.33.1", target_poptracker_version="0.36.0",
             variants={k:dict(display_name=v,flags=["uat"]) for k,v in variants.items()}))
        dump(out/"settings.json", dict(smooth_map_scaling=True, smooth_scaling=True))
        if Image is None:
            # Data-only rebuilds can reuse the previous playtest's unchanged artwork.
            previous = OUTPUT
            if not previous.is_file():
                raise RuntimeError("Install Pillow for the initial build of the tracker artwork.")
            with zipfile.ZipFile(previous) as z:
                if json.loads(z.read("manifest.json"))["package_version"] != VERSION:
                    raise RuntimeError("Rebuild the new tracker artwork using Pillow.")
                for name in z.namelist():
                    if name == "world.png" or (name.startswith(("art/", "seals/panels/")) and name.endswith(".png")):
                        z.extract(name, out)
            markers = world_map.coordinates()
            points = {**markers, **{alias: markers[code] for alias, code in ALIASES.items()}}
        else:
            import icons
            icons.build(out/"art")
            points = world_map.build(out)
        dump(out/"maps.json", [dict(name="Toran",img="world.png",location_size=14,location_border_thickness=2)])
        data = source()
        for key in variants:
            variant(out, key, points, data)
        (out/"scripts").mkdir()
        (out/"scripts/init.lua").write_text(read(Path(__file__).with_name("init.lua")), encoding="utf-8", newline="\n")
        with zipfile.ZipFile(target.with_suffix(".tmp"), "w") as z:
            for f in sorted(out.rglob("*")):
                if f.is_file():
                    z.writestr(zipfile.ZipInfo(f.relative_to(out).as_posix(), (2026, 12, 6, 0, 0, 0)),
                               f.read_bytes(), compress_type=zipfile.ZIP_DEFLATED)
        target.with_suffix(".tmp").replace(target)
    print(f"{target} · {len(data[2])} chests, {len(data[1])} fighters, {len(points)} map assets")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, default=OUTPUT)
    build(parser.parse_args().out)
