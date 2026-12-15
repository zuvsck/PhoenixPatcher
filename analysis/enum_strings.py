#!/usr/bin/env python3
"""Enumerate unique printable strings containing a needle.

Rust keeps every literal in one flat table, so the identifier vocabulary of a
subsystem is visible by filtering the table by substring rather than by trying
to find each candidate by name.
"""
import re
import sys
from pathlib import Path

RUN = re.compile(rb"[\x20-\x7e]{4,}")


def main(path: str, needle: str, max_len: int, min_len: int) -> int:
    data = Path(path).read_bytes()
    low = needle.lower().encode()
    seen: dict[bytes, int] = {}
    for m in RUN.finditer(data):
        s = m.group()
        if low not in s.lower():
            continue
        if len(s) < min_len or len(s) > max_len:
            continue
        seen[s] = seen.get(s, 0) + 1
    for s in sorted(seen):
        print(f"{seen[s]:4d}  {s.decode('ascii')}")
    print(f"\nunique={len(seen)}", file=sys.stderr)
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("usage: enum_strings.py FILE NEEDLE [MAXLEN] [MINLEN]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(
        main(
            sys.argv[1],
            sys.argv[2],
            int(sys.argv[3]) if len(sys.argv) > 3 else 64,
            int(sys.argv[4]) if len(sys.argv) > 4 else 4,
        )
    )
