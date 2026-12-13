"""Generate checked references to the user's own S1 event commands, never dialogue dumps.

Each line number below is a byte offset of a verified STORYMSG in the original
room script. Keep the game text by default. Only condense an unusually long line
or change a reference that no longer makes sense with shuffled items/party.
"""
import argparse
import hashlib
import json
from pathlib import Path

DEST = Path(__file__).resolve().parents[2] / "src/SuikodenRandomizer.Unified/ToranSurvey/ToranLiberationScenes.Data.cs"


def edit(at, text):
    return at, text


def sound(at):
    return "sound", at


def choice(at):
    return "choice", at


# Objective, village, room, event, selected lines and cues in playback order.
# Preserve scene dialogue as dialogue. There are no copies of the original
# party, quest flag, camera, teleport, chapter or reward instructions here.
SCENES = [
    ("rockland", "va2", 0, 28, 75, sound(84), 131, 142, 158,
     edit(169, "Odessa will want to hear about this.∠Try the clock at the Lenankamp inn.")),
    ("earring", "va3", 1, 39, 251,
     edit(273, "Take my earring to Mathiu in Seika.∠He'll know what to do."), 586),
    ("seika", "vb1", 5, 18,
     edit(58, "Odessa chose well. From now on, I'll call you∠Commander."),
     edit(124, "We'll need a stronghold. There's an abandoned∠castle on Lake Toran. Try the boats at Kaku.")),
    ("plans", "va5", 1, 3, 67,
     edit(111, "Mose will have the plans. Once Toran is yours,∠my freight boat sails from Kaku to Kirov.")),
    ("astral", "va4", 11, 3,
     edit(58, "These stars can tell you where to look.∠What you do with that knowledge is up to you.")),
    ("kirinji", "vb3", 2, 7,
     edit(403, "Kirinji! I thought I'd seen the last of it."),
     edit(609, "You have my thanks. Krin left a rope at∠Moravia. It'll get you across the gap.")),
    ("trail", "vb6", 1, 3,
     edit(21, "There's a spell on these woods. Follow the∠marks I've cut in the trees.")),
    ("cane", "vc3", 32, 1, sound(0),
     edit(10, "The vault record bears the Imperial seal.")),
    ("cannon", "vc2", 9, 4,
     edit(22, "You broke into my vault?! Ha! A deal's a deal.∠I'll build the Firewind Cannon. That'll shatter∠their Burning Mirror."), 33),
    ("engine", "vd3", 0, 5, 71, 89,
     edit(101, "Hear that? With this Engine, even the Dunan∠Rapids won't stop us!")),
    ("abduction", "vd4", 0, 0, 72, 81, sound(88),
     edit(95, "Milich! He's taken Liukan to Soniere!∠We'll need forged orders to get him out.")),
    ("orders", "vd1", 1, 0, 79,
     edit(103, "You need the seal on these orders copied?∠Fine. Tell Mathiu he owes me a drink.")),
    ("orders", "vd1", 5, 0, 117,
     edit(126, "Yes? ...Oh. I mean, who's Tesla?"),
     edit(152, "Mathiu again? Fine. Pass me the orders.∠Nobody at Soniere will spot the difference.")),
    ("liukan", "vd5", 7, 0, sound(36), 55, 91,
     edit(67, "Take this for the pollen at Scarleticia.∠Now, about those sleeping dragons...")),
    ("milich", "vd6", 0, 0, 171, sound(178), 312, 324,
     edit(725, "Then it was the rune all along...∠I'll do what I can to persuade Kasim.")),
    ("spears", "vg3", 1, 2,
     edit(62, "So Odessa's plans got through. Good. With∠this sample I can finish the next batch."), 74,
     edit(86, "The finest I've made! Now we'll need boats∠to carry them. Try Kun To in Kirov.")),
    ("fleet", "vg1", 6, 0, 92, 126, 151),
    ("village", "ve1", 0, 6, 158, 170, 182, 194),
    ("sword", "ve2", 22, 4, 153, 171, 189, 269, sound(294)),
    ("vincent", "vf1", 0, 2,
     edit(181, "Ah, my childhood playground! See that boulder?∠There's a passage behind it."), 193, 205),
    ("diagnosis", "vf1", 8, 4, 82, 96, 144,
     edit(156, "I need Moonlight Herb. Milia can fly you to∠Seek Valley to deal with the Crystal Core.")),
    ("diagnosis", "vf3", 2, 8,
     edit(5, "The dragons were poisoned. I need Moonlight∠Herb. Milia can fly you to Seek Valley.")),
    ("alliance", "vf3", 2, 13, 58, 284),
    ("checkpoint", "vd7", 0, 6, 14,
     edit(46, "Leave my men in peace and I'll open the road∠to Moravia.")),
    ("warren", "vh1", 13, 2, 65, 114, 206),
    ("kasim", "vh1", 5, 2,
     edit(19, "Kasim, look at us. What good will another∠battle do the Empire?"), 52),
    ("floodgate", "vs1", 6, 0, 35, sound(108)),
    ("kwanda", "vc6", 14, 7,
     edit(11, "Teo's boy, leading the rebels? Then face me!∠I'll show you why they call me the Iron Wall!"), sound(23)),
    ("teo", "vb7d", 1, 1, 16,
     edit(132, "My own son... I still serve the Emperor.∠Will you accept my challenge?"),
     choice(185), 214, sound(223)),
    ("neclord", "ve3", 23, 0, 67, 87, 99,
     edit(111, "You make it sound as if I'm going to lose.")),
    ("herb", "vf2", 9, 0, 14, sound(21)),
    ("venus", "vs1", 6, 2, 14, sound(21)),
    ("sonya", "vs1", 2, 0, 10,
     edit(80, "Why did you betray the Empire? Why did you∠betray General Teo... your own father?")),
]
for index in range(4):
    SCENES.append((f"painting{4-index}", "ve3", 5, index, 6, choice(14), ("click", 41)))


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def generate(corpus):
    tables = {r["assetName"]: r for r in load(corpus / "original-tables.json")}
    bases = load(corpus / "dialogue-bases.json")
    ids = {x["srcId"]: x["dstId"] for x in reversed(load(corpus / "text_gsd1_tbl.json")["data"]["tableList"])}
    english = {x["id"]: x["text"] for x in load(corpus / "text_gsd1_en.json")["data"]["textList"]}
    with (corpus / "original-events.jsonl").open(encoding="utf-8-sig") as stream:
        events = {(r["assetName"], r["mapIndex"], r["eventIndex"]): bytes(r["eventCom"])
                  for r in map(json.loads, stream)}
    lines = ["// Generated by tools/s1_open_world/liberation_scenes.py from the installed event tables.",
             "namespace SuikodenRandomizer.AvatarPlugin;", "",
             "internal static partial class ToranLiberationScenes", "{",
             "    internal static readonly Scene[] All =", "    {"]
    for name, asset, room, event, *beats in SCENES:
        src = events[asset, room, event]
        signature = hashlib.sha256(src).hexdigest().upper()
        lines.append(f'        new("{name}", "{asset}", {room}, {event}, {len(src)}, "{signature}",')

        def message(at):
            assert src[at] == 28
            num = tables[asset]["sce_msg"][src[at+2]]["ids"][src[at+3]]
            legacy = num & 65535 if num & 65536 else bases[asset]["textBaseId"] + num
            canonical = ids.get(legacy, legacy)
            assert english[canonical].strip()
            return canonical

        cues = []
        for entry in beats:
            at, text = entry if isinstance(entry, tuple) else (entry, None)
            if at == "sound":
                assert src[text] == 65
                cues.append(f"Sound({text})")
            elif at == "choice":
                assert src[text] == 23 and src[text+2:text+5] == bytes([18, 1, 8])
                assert src[text+13:text+20] == bytes([5, 0, 2, 1, 24, 47, 130])
                message(text+5)
                message(text+9)
                cues.append(f"Choice({text})")
            elif at == "click":
                assert src[text:text+10] == bytes([10, 5, 0, 0, 3, 20, 20, 2, 65, 239])
                message(text+10)
                cues.append(f"Click({text})")
            else:
                canonical = message(at)
                if src[at-5] in (11, 23) and src[at-3] == 18:
                    start = at-5
                elif src[at-2] in (11, 23):
                    start = at-2
                elif src[at-6] == 0:
                    start = at-6
                else:
                    raise ValueError(f"Missing window for {name} at {at}")
                assert src[at+4] == 2 and src[at+5] == {0: 1, 11: 12, 23: 24}[src[start]], (name, at)
                if text:
                    assert max(map(len, text.split("∠"))) <= 54 and len(text.split("∠")) <= 3
                else:
                    assert len(english[canonical]) <= 400 and "has joined" not in english[canonical]
                edit_text = ", " + json.dumps(text, ensure_ascii=False) if text else ""
                cues.append(f"Line({start}, {canonical}{edit_text})")
        lines.append("            " + ",\n            ".join(cues) + "),")
    return "\n".join(lines + ["    };", "}", ""])


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("corpus", type=Path)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    output = generate(args.corpus)
    if args.check:
        if DEST.read_text(encoding="utf-8-sig") != output:
            raise SystemExit("Liberation scene references changed")
    else:
        DEST.write_text(output, encoding="utf-8", newline="\n")
    print(f"Validated {len(SCENES)} abridged events against original scripts and message tables.")
