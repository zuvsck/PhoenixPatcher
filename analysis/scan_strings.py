#!/usr/bin/env python3
"""Targeted byte-pattern scanner over large PE binaries.

Prints match counts plus printable context windows around each hit so the
layout of the surrounding string table is visible without dumping the file.
"""
import mmap
import re
import sys
from pathlib import Path

ASCII_RE = re.compile(rb"[\x20-\x7e]{4,}")


def context(buf: bytes, off: int, before: int = 60, after: int = 160) -> str:
    lo = max(0, off - before)
    window = buf[lo:off + after]
    return "".join(chr(b) if 0x20 <= b <= 0x7E else "." for b in window)


def main(path: str, patterns: list[str], max_hits: int = 6) -> int:
    p = Path(path)
    if not p.is_file():
        print(f"no such file: {p}", file=sys.stderr)
        return 2
    with p.open("rb") as fh:
        with mmap.mmap(fh.fileno(), 0, access=mmap.ACCESS_READ) as mm:
            for pat in patterns:
                needle = pat.encode()
                hits = []
                start = 0
                while len(hits) < max_hits:
                    idx = mm.find(needle, start)
                    if idx < 0:
                        break
                    hits.append(idx)
                    start = idx + 1
                total = 0
                start = 0
                while True:
                    idx = mm.find(needle, start)
                    if idx < 0:
                        break
                    total += 1
                    start = idx + 1
                print(f"\n=== {pat!r} -> {total} hit(s) ===")
                for off in hits:
                    print(f"  @0x{off:X}  {context(mm, off)}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("usage: scan_strings.py FILE PATTERN [PATTERN...]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1], sys.argv[2:]))
