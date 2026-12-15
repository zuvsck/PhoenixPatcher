#!/usr/bin/env python3
"""Dump printable ASCII runs from a byte range of a binary.

Used to read contiguous string tables (Rust string literals are packed
back-to-back in .rdata with no separators), so a region dump is the only way
to see every literal the code can reference without a disassembler.
"""
import mmap
import sys
from pathlib import Path

MIN_LEN = 3


def main(path: str, start: int, end: int) -> int:
    p = Path(path)
    if not p.is_file():
        print(f"no such file: {p}", file=sys.stderr)
        return 2
    with p.open("rb") as fh, mmap.mmap(fh.fileno(), 0, access=mmap.ACCESS_READ) as mm:
        end = min(end, len(mm))
        chunk = mm[start:end]
    run = bytearray()
    run_start = 0
    out = []
    for i, b in enumerate(chunk):
        if 0x20 <= b <= 0x7E:
            if not run:
                run_start = start + i
            run.append(b)
        else:
            if len(run) >= MIN_LEN:
                out.append((run_start, run.decode("ascii")))
            run.clear()
    if len(run) >= MIN_LEN:
        out.append((run_start, run.decode("ascii")))
    for off, s in out:
        print(f"0x{off:08X}  {s}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 4:
        print("usage: dump_region.py FILE START END  (decimal or 0x hex)", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1], int(sys.argv[2], 0), int(sys.argv[3], 0)))
