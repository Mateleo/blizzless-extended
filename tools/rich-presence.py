#!/usr/bin/env python3
"""Writes the enUS rich presence streams the 2.8.0 client looks up, as Battle.net depot files.

    python3 tools/rich-presence.py [depot dir]     (default: src/DiIiS-NA/depot)

The client builds the status line friends see from a line in stream rprs and up to four values, each looked
up by id in its own stream (field ids and values traced in the client and checked against a real session):

    rprs  the line                    0 in menus, 1 campaign, 100-104 adventure, 300 challenge rift
    hlvl  field 0x70005, difficulty   0 Normal ... 19 Torment XVI
    acts  field 0x70001, act          0, 100, 200, 300, 400
    ques  field 0x70002, quest        the quest SNO cut to a signed 16-bit number
    rlvl  field 0x70006, rift level   the greater rift level

Blizzard's depot no longer has these files, so they are written here. Each file is a ZpmC container (magic,
u32 0, u64 size, zlib) around an XML locale table, named by its sha256. The script prints the hashes for
ResourceService.
"""
import hashlib
import os
import struct
import sys
import zlib
from xml.sax.saxutils import escape

# rprs line ids, from the client's presence builder (BnetGames, 0x14065e290 in 2.8.0.99920). Line 4 is used
# for a sixth adventure state the server never sends; it reads like plain adventure.
LINES = {
    0: "In Menus",
    1: "$0x70005 - $0x70001 - $0x70002",
    2: "$0x70005 - Infernal Machine",
    3: "Brawling",
    4: "$0x70005 - Adventure Mode",
    100: "$0x70005 - Adventure Mode",
    101: "$0x70005 - In Town",
    102: "$0x70005 - Nephalem Rift",
    103: "$0x70005 - Realm of Trials",
    104: "Greater Rift Level $0x70006",
    300: "Challenge Rift",
}

DIFFICULTIES = ["Normal", "Hard", "Expert", "Master"] + [
    "Torment " + r for r in "I II III IV V VI VII VIII IX X XI XII XIII XIV XV XVI".split()]

ACTS = {0: "Act I", 100: "Act II", 200: "Act III", 300: "Act IV", 400: "Act V"}

# Campaign quests (the server's QuestSystem/Act*.cs) and their names from the game's
# enUS StringList\Quest_<name>.stl, key "Name".
QUESTS = [
    (87700, "The Fallen Star"), (72095, "The Legacy of Cain"), (72221, "A Shattered Crown"),
    (72061, "Reign of the Black King"), (117779, "Sword of the Stranger"), (72738, "The Broken Blade"),
    (73236, "The Doom in Wortham"), (72546, "Trailing the Coven"), (72801, "The Imprisoned Angel"),
    (136656, "Return to New Tristram"),
    (80322, "Shadows in the Desert"), (93396, "The Road to Alcarnus"), (74128, "City of Blood"),
    (57331, "A Royal Audience"), (78264, "Unexpected Allies"), (78266, "Betrayer of the Horadrim"),
    (57335, "Blood and Sand"), (57337, "The Black Soulstone"), (121792, "The Scouring of Caldeum"),
    (57339, "Lord of Lies"),
    (93595, "The Siege of Bastion's Keep"), (93684, "Turning the Tide"), (93697, "The Breached Keep"),
    (203595, "Tremors in the Stone"), (101756, "Machines of War"), (101750, "Siegebreaker"),
    (101758, "Heart of Sin"),
    (112498, "Fall of the High Heavens"), (113910, "The Light of Hope"), (114795, "Beneath the Spire"),
    (114901, "Prime Evil"),
    (251355, "The Fall of Westmarch"), (284683, "Souls of the Dead"), (285098, "The Harbinger"),
    (257120, "The Witch"), (263851, "The Pandemonium Gate"), (273790, "The Battlefields of Eternity"),
    (269552, "Breaching the Fortress"), (273408, "Angel of Death"),
]

MAX_RIFT_LEVEL = 150


def quest_id(sno):
    """The client sends a quest as (short)sno."""
    return struct.unpack("<h", struct.pack("<H", sno & 0xFFFF))[0]


def table(entries):
    rows = "".join(f'\t<e id="{i}">{escape(text)}</e>\n' for i, text in entries)
    return ('<?xml version="1.0" encoding="UTF-8"?>\n'
            '<Locale xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" '
            'xsi:noNamespaceSchemaLocation="110n_output.xsd" locale="enUS">\n'
            f"{rows}</Locale>\n").encode("utf-8")


def container(xml):
    return b"ZpmC" + struct.pack("<IQ", 0, len(xml)) + zlib.compress(xml, 9)


def main():
    depot = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "src", "DiIiS-NA", "depot")
    ids = [quest_id(sno) for sno, _ in QUESTS]
    assert len(set(ids)) == len(ids), "two quests share a 16-bit id"
    streams = {
        "rprs": sorted(LINES.items()),
        "hlvl": list(enumerate(DIFFICULTIES)),
        "acts": sorted(ACTS.items()),
        "ques": [(quest_id(sno), name) for sno, name in QUESTS],
        "rlvl": [(n, str(n)) for n in range(1, MAX_RIFT_LEVEL + 1)],
    }
    for stream, entries in streams.items():
        data = container(table(entries))
        sha = hashlib.sha256(data).hexdigest()
        with open(os.path.join(depot, f"{sha}.d3s"), "wb") as f:
            f.write(data)
        print(f"{stream} {sha}")


if __name__ == "__main__":
    main()
