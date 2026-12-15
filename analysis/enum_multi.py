#!/usr/bin/env python3
"""Enumerate printable strings matching any of several needles in one pass.

Reading a 535 MB image once per needle is wasteful; this keeps a single pass
and buckets each hit by the needle that matched. Output is capped per needle so
a broad token like "override" does not bury the specific ones.
"""
import re
import sys
from pathlib import Path

RUN = re.compile(rb"[\x20-\x7e]{4,}")


def main(path: str, needles: list[str], max_len: int, min_len: int, cap: int) -> int:
    data = Path(path).read_bytes()
    low = [(n, n.lower().encode()) for n in needles]
    buckets: dict[str, dict[bytes, int]] = {n: {} for n in needles}

    for m in RUN.finditer(data):
        s = m.group()
        if len(s) < min_len or len(s) > max_len:
            continue
        ls = s.lower()
        for name, nb in low:
            if nb in ls:
                buckets[name][s] = buckets[name].get(s, 0) + 1

    for name in needles:
        hits = buckets[name]
        print(f"##### {name}  unique={len(hits)}")
        for s in sorted(hits)[:cap]:
            print(f"{hits[s]:5d}  {s.decode('ascii', 'replace')}")
        if len(hits) > cap:
            print(f"      ... {len(hits) - cap} more")
        print()
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print(
            "usage: enum_multi.py FILE NEEDLE [NEEDLE...] [--max N] [--min N] [--cap N]",
            file=sys.stderr,
        )
        raise SystemExit(2)
    args = sys.argv[1:]
    max_len, min_len, cap = 96, 5, 40
    rest: list[str] = []
    i = 0
    while i < len(args):
        if args[i] == "--max":
            max_len = int(args[i + 1])
            i += 2
        elif args[i] == "--min":
            min_len = int(args[i + 1])
            i += 2
        elif args[i] == "--cap":
            cap = int(args[i + 1])
            i += 2
        else:
            rest.append(args[i])
            i += 1
    raise SystemExit(main(rest[0], rest[1:], max_len, min_len, cap))
