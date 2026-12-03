#!/usr/bin/env python3
"""Read the activity log (235): where people play, and what each area pays.

    python3 activity.py                      # LIVE, this month
    python3 activity.py --since 2026-12-03   # from a date (UTC)
    python3 activity.py --months 3           # this month and the two before
    python3 activity.py --test               # sg-test instead
    python3 activity.py --file a.jsonl ...   # local copies (e.g. from the nightly pull)
    python3 activity.py --player "Hobo"      # one character's areas, by hour of presence

The server (ShadowgainActivity.cs, dial activity_log_interval_seconds) writes
/ace/Logs/sgactivity-YYYY-MM.jsonl: a "pulse" line every interval and one "player" line per online
character. Each player line carries, per landblock since the previous pulse:
    kills       creatures the player had a damage share in (at the creature's landblock)
    kill_value  their base XP worth (XpOverride x damage share) - what the area pays per kill
    use_xp      unified-progression XP - the REAL levelling source while kill_xp_grants_level is off
    kill_xp / fellow_xp / quest_xp / other_xp   XP through UpdateXpAndLevel, by type
Presence comes from the line's own "lb" (where the player stood at the pulse).

Presence data is STAFF-ONLY (memory: presence-is-gated-never-public). Nothing here is published.

Area names come from portals whose destination is inside that landblock (ace_world), cached in
snaps/landblock-names.tsv. Delete the cache to rebuild it. Outdoor landblocks show as "outdoor XXYY".
"""
import argparse
import datetime as dt
import json
import os
import subprocess
import sys
from collections import defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
NAMES = os.path.join(HERE, "snaps", "landblock-names.tsv")

LIVE = ("root@137.184.1.44", os.path.expanduser("~/.ssh/shadowgain_root_ed25519"), "/opt/ACE/Logs")
TEST = ("chris@192.168.20.20", os.path.expanduser("~/.ssh/id_ed25519"), "/home/chris/shadowgain/Logs")

XP_KEYS = ("use_xp", "kill_xp", "fellow_xp", "quest_xp", "other_xp")


def months_back(n):
    d = dt.date.today().replace(day=1)
    out = []
    for _ in range(n):
        out.append(d.strftime("%Y-%m"))
        d = (d - dt.timedelta(days=1)).replace(day=1)
    return out


def fetch(target, months):
    host, key, logs = TEST if target == "test" else LIVE
    files = " ".join(f"{logs}/sgactivity-{m}.jsonl" for m in months)
    cmd = ["ssh", "-i", key, "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=no",
           "-o", "UserKnownHostsFile=/dev/null", "-o", "LogLevel=ERROR", host,
           f"for f in {files}; do [ -f $f ] && cat $f; done; true"]
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode != 0:
        sys.exit(f"fetch failed: {r.stderr.strip()}")
    return r.stdout.splitlines()


def names():
    if not os.path.exists(NAMES):
        os.makedirs(os.path.dirname(NAMES), exist_ok=True)
        sql = ("SELECT HEX(p.obj_Cell_Id>>16), MIN(s.value) FROM weenie_properties_position p "
               "JOIN weenie_properties_string s ON s.object_Id=p.object_Id AND s.type=1 "
               "WHERE p.position_Type=2 AND (p.obj_Cell_Id & 0xFFFF) >= 0x100 GROUP BY 1")
        r = subprocess.run(["bash", os.path.join(HERE, "sql.sh"), "--db", "ace_world", sql],
                           capture_output=True, text=True)
        if r.returncode != 0:
            print(f"(area names unavailable: {r.stderr.strip()})", file=sys.stderr)
            return {}
        with open(NAMES, "w") as f:
            f.write(r.stdout)
    out = {}
    for line in open(NAMES):
        parts = line.rstrip("\n").split("\t")
        if len(parts) == 2:
            out[parts[0].upper().zfill(4)] = parts[1].replace(" Portal", "")
    return out


def label(lb, nm):
    return nm.get(lb) or f"outdoor {lb}"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--test", action="store_true")
    ap.add_argument("--since")
    ap.add_argument("--months", type=int, default=1)
    ap.add_argument("--file", nargs="+")
    ap.add_argument("--player")
    a = ap.parse_args()

    if a.file:
        lines = [l for f in a.file for l in open(f, encoding="utf-8")]
    else:
        lines = fetch("test" if a.test else "live", months_back(a.months))

    since = a.since or ""
    nm = names()

    pulse_secs = {}
    presence = defaultdict(float)                 # lb -> player-seconds present
    present_players = defaultdict(set)
    area = defaultdict(lambda: defaultdict(int))  # lb -> metric -> sum
    player_area = defaultdict(lambda: defaultdict(float))
    player_hours = defaultdict(float)
    first = last = None

    for raw in lines:
        try:
            r = json.loads(raw)
        except ValueError:
            continue
        t = r.get("t", "")
        if t < since:
            continue
        first = first or t
        last = t
        if r.get("type") == "pulse":
            pulse_secs[t] = r.get("secs", 300)
            continue
        if r.get("type") != "player":
            continue
        who = r.get("char", "?")
        if a.player and who.lstrip("+").lower() != a.player.lstrip("+").lower():
            continue
        secs = pulse_secs.get(t, 300)
        if r.get("online") and r.get("lb"):
            presence[r["lb"]] += secs
            present_players[r["lb"]].add(who)
            player_area[who][r["lb"]] += secs
            player_hours[who] += secs
        for lb, m in (r.get("areas") or {}).items():
            for k, v in m.items():
                area[lb][k] += v

    if first is None:
        print("No activity in range.")
        return

    print(f"Activity {first} .. {last}" + (f"  (player: {a.player})" if a.player else ""))
    print()
    rows = []
    for lb in set(presence) | set(area):
        hrs = presence[lb] / 3600
        m = area[lb]
        rows.append((hrs, lb, m))
    rows.sort(key=lambda x: -x[0])
    print(f"{'area':32} {'lb':4} {'hrs':>6} {'ppl':>3} {'kills':>6} {'kills/h':>7} {'kill_val/h':>10} {'use_xp/h':>10}")
    for hrs, lb, m in rows:
        per = (lambda v: f"{v / hrs:,.0f}" if hrs >= 0.05 else "-")
        print(f"{label(lb, nm)[:32]:32} {lb:4} {hrs:6.1f} {len(present_players[lb]):3} "
              f"{m['kills']:6} {per(m['kills']):>7} {per(m['kill_value']):>10} {per(m['use_xp']):>10}")

    print()
    print(f"{'player':20} {'hrs':>6}  top areas by time")
    for who, hrs in sorted(player_hours.items(), key=lambda x: -x[1]):
        top = sorted(player_area[who].items(), key=lambda x: -x[1])[:3]
        desc = ", ".join(f"{label(lb, nm)} {s / 3600:.1f}h" for lb, s in top)
        print(f"{who[:20]:20} {hrs / 3600:6.1f}  {desc}")


if __name__ == "__main__":
    main()
