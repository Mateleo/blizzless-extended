#!/usr/bin/env python3
"""Record the native pilot or audit a JSONL trace from either campaign harness."""
import argparse
from collections import Counter, defaultdict
from itertools import combinations
import json
import math
import os
import time
from pathlib import Path
import subprocess
from urllib.parse import urlencode
from urllib.request import urlopen


# Minimum distinct live actors revealed over a completed objective, per observer.
# Don't require every member of a wave to survive until the same sample.
EXPECTED = {
    (72095, 28): {"_leah": 1},
    (72095, 43): {"_leah_adriacellar": 1, "_unique_captaindaltyn": 1, "_zombieskinny_a": 4},
    (72095, 15): {"_skeleton_a_cain_unique": 1, "_cain_intro": 1},
    (72095, 11): {"_skeletonking_ghost": 1, "_cain_intro": 1, "_skeleton_cain": 3},
    (72061, 56): {"_templarnpc": 1},
    (80322, -1): {"_leahrefugeecamp": 1},
    (80322, 102): {"_enchantressnpc": 1},
    (93595, -1): {"_tyrael_act3": 1},
    (93697, 1): {"_gluttony": 1},
    (112498, -1): {"_tyrael": 1, "_imperius": 1},
    (112498, 15): {"_terrordemon_a_unique_1000monster": 1},
    (251355, -1): {"_x1_ghost_dark_introoverlook": 1, "_x1_npc_lorathnahr": 1},
    (284683, 32): {"_pt_mystic_novendor_nonglobalfollower": 1},
}
ESCORTS = {
    (72095, 28): "_leah",
    (72095, 43): "_leah_adriacellar",
    (80322, 102): "_enchantressnpc",
    (284683, 32): "_pt_mystic_novendor_nonglobalfollower",
}
VARIANTS = {"_leah_adriacellar": "_leah", "_caindungeon": "_cain", "_cain_intro": "_cain"}
STORY = {"_caindungeon", "_leah", "_cain", "_cain_intro", "_leah_adriacellar", "_tyrael_act3",
         "_enchantressnpc", "_x1_npc_lorathnahr", "_skeletonking_ghost"}
# Invisible helper actors that scripts place, often several on one spot: nobody to see twice.
HELPERS = {"_generic_proxy"}


def distance(a, b):
    return math.dist([a[k] for k in "xyz"], [b[k] for k in "xyz"])


class Observer:
    def __init__(self, frame, report):
        self.last = frame
        self.report = report
        self.seen = defaultdict(set)
        self.since = {}
        self.sent = set()
        self.attacks = set()
        self.nearby = set()
        self.first_tick = frame["tick"]
        self.garden = None
        self.exited_passage = False
        self.at_gate = False
        self.goals = defaultdict(set)
        self.previous = {}

    def flag(self, issue):
        if issue not in self.sent:
            self.sent.add(issue)
            self.report(self.last, issue)

    def sample(self, frame):
        self.at_gate |= frame["atGate"]
        previous = self.last
        self.last = frame
        if previous["world"] == "trdun_cain_intro" and frame["world"] == "trout_town":
            self.exited_passage = True
        if previous["world"] != frame["world"] or frame["time"] - previous["time"] > 1250:
            self.since.clear()
            self.previous.clear()
        active = {}
        groups = defaultdict(list)

        def sustained(issue, duration=1000):
            start = active[issue] = self.since.get(issue, frame["time"])
            if frame["time"] - start >= duration:
                self.flag(issue)

        current = {}
        for a in frame["actors"]:
            if a["dead"]:
                continue
            name, key = a["sno"], a["id"]
            if name == "_caindungeon" and distance(a, frame) < 35:
                self.garden = self.garden or a
            if a["known"] and not a["visible"]:
                sustained(f"hidden but still revealed {name} #{key}")
            if not (a["known"] and a["visible"]):
                if a["escort"] and a["owner"] == frame["player"]:
                    sustained(f"owner cannot see escort {name} #{key}", 3000)
                continue
            self.seen[name].add(key)
            if a["escort"] and distance(a, frame) <= 35:
                self.nearby.add(name)
            # Scripted legs update the server position to the destination immediately.
            if a.get("goal") and name in STORY and (
                    a.get("scripted") or math.dist(a["goal"], [a[k] for k in "xyz"]) > 2):
                self.goals[name].add(tuple(a["goal"]))
            if a["escort"] and a["attack"] is not None and a["attack"] >= self.first_tick:
                self.attacks.add(name)
            if a["escort"] and a["owner"] == frame["player"] and distance(a, frame) > 45:
                sustained(f"escort left behind {name} #{key}", 4000)
            if (a["npc"] or a["escort"] or name in STORY or name == "_skeleton_cain") and name not in HELPERS:
                # Story variants have different SNOs but portray the same person.
                groups[VARIANTS.get(name, name)].append(a)
                current[key] = a
                if key in self.previous and 0 < frame["time"] - previous["time"] <= 500:
                    # A waypoint relocates the hero and their escort together.
                    together = a["escort"] and distance(frame, previous) > 25 and distance(a, frame) < 10
                    # One left far behind catches up in one step, as PlaythroughRules allows.
                    caught_up = a["escort"] and distance(self.previous[key], previous) > 40 and distance(a, frame) < 40
                    if not together and not caught_up and distance(a, self.previous[key]) > 25 and (
                            name in STORY or a["escort"]):
                        self.flag(f"position jump {name} #{key}")
        for name, group in groups.items():
            for a, b in combinations(group, 2):
                if name == "_skeleton_cain" and a.get("goal") and a["goal"] == b.get("goal"):
                    sustained(f"shared cinematic destination {name} {a['goal']}")
                gap = distance(a, b)
                if gap < 0.6 or (gap < 12 and (name in STORY or a["escort"] or b["escort"])):
                    ids = sorted([a["id"], b["id"]])
                    ranges = sorted(str(a.get("range")) for a in (a, b))
                    sustained(f"overlap or duplicate {name} {ids} ranges {ranges}")
        # Returning to town may be the final sampled step. Leaving the garden
        # is enough to close this observation even if no quest update follows.
        if (frame["quest"], frame["step"]) == (72095, 19) and self.garden and distance(frame, self.garden) > 90:
            self.check_garden()
        self.previous = current
        self.since = active

    def check_garden(self):
        if (self.garden or self.exited_passage) and not self.goals["_caindungeon"]:
            self.flag("no visible Cain walk to the garden platform")

    def complete(self, following):
        step = self.last["quest"], self.last["step"]
        # A party member in town also receives the global step change.
        if step == (72095, 28) and not self.at_gate:
            return False
        # A skip or an abandoned passage advances to the guard without showing
        # the remaining cast. Neither counts as coverage of the full cinematic.
        if step == (72095, 11):
            skip = following.get("skipped")
            if (skip is not None and skip >= self.first_tick) or following["world"] != "trdun_cain_intro":
                return False
        for name, count in EXPECTED.get(step, {}).items():
            actual = len(self.seen[name])
            if actual < count:
                self.flag(f"observed {actual}/{count} {name}")
        if step == (72095, 19):
            self.check_garden()
            if not self.goals["_cain_intro"]:
                self.flag("no Cain movement destination observed on exit")
            # A global turn-in by a teammate cannot certify both walks.
            if not self.exited_passage:
                return False
        if step in ESCORTS:
            name = ESCORTS[step]
            if name not in self.nearby:
                self.flag(f"no nearby escort {name}")
        if step == (72095, 43) and "_leah_adriacellar" not in self.attacks:
            self.flag("no Leah combat action observed")
        return True


def audit(frames, report, completed=None):
    observers = {}
    coverage = Counter()
    for f in frames:
        key = f["game"], f["hero"]
        stage = f["quest"], f["step"]
        obs = observers.get(key)
        if obs and stage != (obs.last["quest"], obs.last["step"]):
            checked = obs.complete(f)
            if checked and completed is not None:
                completed.add((obs.last["quest"], obs.last["step"]))
            obs = None
        if not obs:
            observers[key] = obs = Observer(f, report)
        obs.sample(f)
        coverage[f["act"], *stage] += 1
    return coverage


def record(path, heroes, seconds, shots):
    previous = {}
    if shots:
        shots.mkdir(parents=True, exist_ok=True)
    host = os.getenv("D3PILOT_HOST", "127.0.0.1")
    port = int(os.getenv("D3PILOT_PORT", "8083"))
    d3c = os.getenv("D3C", "d3c")
    end = time.monotonic() + seconds
    with open(path, "x", buffering=1) as output:
        while time.monotonic() < end:
            for client, hero in enumerate(heroes, 1):
                query = urlencode({"name": hero, "campaign": 1})
                with urlopen(f"http://{host}:{port}/debug/pilot?{query}", timeout=5) as response:
                    frame = json.load(response)
                if frame.get("loading"):
                    continue
                if "actors" not in frame or "time" not in frame:
                    raise RuntimeError(f"{hero}: {frame.get('error', 'campaign snapshot unavailable')}")
                print(json.dumps(frame, separators=(",", ":")), file=output)
                stage = frame["game"], frame["world"], frame["quest"], frame["step"]
                if shots and previous.get(hero) != stage:
                    filename = shots / f'{frame["time"]}-c{client}-{frame["quest"]}-{frame["step"]}.png'
                    subprocess.run([d3c, str(client), "shot", str(filename)], check=True, timeout=10)
                previous[hero] = stage
            time.sleep(.25)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trace")
    parser.add_argument("--record", nargs="+", metavar="HERO")
    parser.add_argument("--seconds", type=int, default=60)
    parser.add_argument("--shots", type=Path, help="capture each native client on step/world changes")
    parser.add_argument("--all-acts", action="store_true", help="require samples from each act")
    parser.add_argument("--require", action="append", default=[], metavar="QUEST/STEP",
                        help="fail if this quest step was not observed through transition")
    parser.add_argument("--headless", nargs=argparse.REMAINDER, help="run HeadlessPlay with the remaining arguments")
    args = parser.parse_args()
    status = 0
    if args.headless is not None:
        if not args.headless or args.record or Path(args.trace).exists():
            parser.error("--headless needs a command and a new trace path, without --record")
        status = subprocess.run([*args.headless, "--campaign-trace", str(Path(args.trace).resolve())]).returncode
        if not Path(args.trace).is_file():
            return status or 2
    if args.record:
        if args.shots and len(args.record) > 2:
            parser.error("d3c supports two displays")
        record(args.trace, args.record, args.seconds, args.shots)
    issues = []

    def report(f, issue):
        issues.append(issue)
        print(f'{f["time"]} game {f["game"]} {f["hero"]} {f["world"]} {f["quest"]}/{f["step"]} {issue}')

    completed = set()
    with open(args.trace) as stream:
        counts = audit(map(json.loads, stream), report, completed)
    acts = sorted({act for act, _, _ in counts})
    print(f"{sum(counts.values())} samples, {len(counts)} quest steps, acts {acts}, {len(issues)} findings")
    if not counts or args.all_acts and not {0, 100, 200, 300, 400}.issubset(acts):
        parser.error("insufficient campaign coverage")
    missing = set(args.require) - {f"{q}/{s}" for q, s in completed}
    if missing:
        parser.error(f"missing completed steps: {sorted(missing)}")
    return status or int(bool(issues))


if __name__ == "__main__":
    raise SystemExit(main())
