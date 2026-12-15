#!/usr/bin/env python3
"""Find direct call sites of a virtual address in a PE image.

Only E8 rel32 is matched, which covers every direct call the compiler emits for
a non-imported function. Indirect calls through vtables are reported separately
by the caller when needed.
"""
import struct
import sys
from pathlib import Path

import numpy as np

from find_refs import parse_pe


def main(path: str, targets_s: list[str]) -> int:
    data = Path(path).read_bytes()
    image_base, sections = parse_pe(data)
    text = next(s for s in sections if s["name"] == ".text")
    text_rva = text["vaddr"]
    raw = data[text["rawptr"] : text["rawptr"] + min(text["rawsize"], text["vsize"])]

    buf = np.frombuffer(raw, dtype=np.uint8)
    n = buf.size
    # E8 rel32: opcode at i, target = va(i) + 5 + rel32
    op = np.flatnonzero(buf[: n - 5] == 0xE8)
    rel = (
        buf[op[:, None] + np.arange(1, 5)]
        .copy()
        .view("<i4")
        .reshape(-1)
        .astype(np.int64)
    )
    site_va = image_base + text_rva + op.astype(np.int64)
    tgt = site_va + 5 + rel

    for ts in targets_s:
        target = int(ts, 0)
        hits = np.flatnonzero(tgt == target)
        print(f"\n===== callers of {target:#x}: {hits.size}")
        for i in hits:
            print(f"  call site {image_base + text_rva + int(op[i]):#x}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("usage: callers.py FILE ADDRESS [ADDRESS...]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1], sys.argv[2:]))
