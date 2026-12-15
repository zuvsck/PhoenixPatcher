#!/usr/bin/env python3
"""Match Discord experiment names against the numeric ids in a phoenix store.

Discord keys experiment assignments by a 32-bit hash of the experiment name.
Several candidate hashes are tried; any hit is reported with the stored entry so
an allowed install can be compared against a blocked one.
"""
import json
import sqlite3
import sys
from pathlib import Path

NAMES = [
    "2026-11-phoenix-app-access",
    "2026-12-phoenix-app-access-desktop",
    "2026-11-phoenix-rollout",
    "2026-12-phoenix-rollout-desktop",
    "2026-11-phoenix-switch-entrypoint",
    "2026-11-phoenix-testing-controls",
    "2026-11-phoenix-public-bug-reporter",
]


def java31(s: str) -> int:
    h = 0
    for ch in s:
        h = (h * 31 + ord(ch)) & 0xFFFFFFFF
    return h


def djb2(s: str) -> int:
    h = 5381
    for ch in s:
        h = ((h * 33) ^ ord(ch)) & 0xFFFFFFFF
    return h


def fnv1a(s: str) -> int:
    h = 0x811C9DC5
    for b in s.encode():
        h ^= b
        h = (h * 0x01000193) & 0xFFFFFFFF
    return h


def load(path: str):
    con = sqlite3.connect(f"file:{path}?mode=ro", uri=True)
    row = con.execute("SELECT v FROM meta WHERE k='experiments'").fetchone()
    con.close()
    if not row:
        return None
    return json.loads(row[0].decode("utf-8"))


def main(paths: list[str]) -> int:
    stores = {}
    for p in paths:
        if not Path(p).exists():
            print(f"skip (missing): {p}")
            continue
        data = load(p)
        if data is None:
            print(f"skip (no experiments row): {p}")
            continue
        stores[p] = data
        counts = {k: len(v) for k, v in data.items() if isinstance(v, dict)}
        print(f"{p}\n   sections={counts}")

    for name in NAMES:
        ids = {"java31": java31(name), "djb2": djb2(name), "fnv1a": fnv1a(name)}
        print(f"\n=== {name}")
        print(f"    ids: {ids}")
        for p, data in stores.items():
            for section, entries in data.items():
                if not isinstance(entries, dict):
                    continue
                for algo, hid in ids.items():
                    hit = entries.get(str(hid))
                    if hit is not None:
                        print(f"    HIT {algo} section={section} in {Path(p).parent.name}: {json.dumps(hit)}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("usage: match_experiments.py CACHE_SQLITE [CACHE_SQLITE...]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1:]))
