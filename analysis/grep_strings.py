#!/usr/bin/env python3
"""Scan a directory tree for printable strings matching patterns.

Reads every file as bytes, extracts ASCII runs of length >= 4 and reports the
runs that contain any needle. Used against on-disk caches (leveldb, json blobs)
where the interesting key names sit between binary framing bytes.
"""
import sys
from pathlib import Path

MIN_LEN = 4
CHUNK = 1 << 22


def runs(blob: bytes):
    start = None
    for i, b in enumerate(blob):
        if 0x20 <= b <= 0x7E:
            if start is None:
                start = i
        else:
            if start is not None and i - start >= MIN_LEN:
                yield start, blob[start:i].decode("ascii")
            start = None
    if start is not None and len(blob) - start >= MIN_LEN:
        yield start, blob[start:].decode("ascii")


def main(root: str, needles: list[str]) -> int:
    base = Path(root)
    if not base.exists():
        print(f"missing: {base}", file=sys.stderr)
        return 2
    lowered = [n.lower() for n in needles]
    hits = 0
    for f in sorted(base.rglob("*")):
        if not f.is_file():
            continue
        try:
            data = f.read_bytes()
        except OSError:
            continue
        for off, s in runs(data):
            low = s.lower()
            if any(n in low for n in lowered):
                hits += 1
                if hits > 400:
                    print("... truncated at 400 hits")
                    return 0
                shown = s if len(s) <= 300 else s[:300] + "..."
                print(f"{f.name}@0x{off:X}  {shown}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("usage: grep_strings.py DIR NEEDLE [NEEDLE...]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1], sys.argv[2:]))
