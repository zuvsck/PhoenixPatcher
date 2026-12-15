#!/usr/bin/env python3
"""Locate the Phoenix access-gate decision function by structure, not address.

Anchors, in order:
  1. the literal "desktop_access_gate_blocked" (one occurrence in the image);
  2. the RIP-relative lea that loads it (the analytics emitter);
  3. call instructions near that lea — the decision function is the one target
     called more than once from that window;
  4. the target must begin a function in .pdata, which rules out a stray E8.

Locating by structure is what makes the patch survive a new build; a hardcoded
address would be stale after the next update.
"""
import struct
import sys
from pathlib import Path

from find_refs import disp_scan, off_to_rva, parse_pe
from func_at import load_pdata

ANCHOR = b"desktop_access_gate_blocked"
WINDOW_BACK = 160
WINDOW_FWD = 24


def main(path: str) -> int:
    data = Path(path).read_bytes()
    image_base, sections = parse_pe(data)
    entries = load_pdata(data, sections)
    begins = {e[0] for e in entries}
    text = next(s for s in sections if s["name"] == ".text")
    text_raw = data[text["rawptr"] : text["rawptr"] + min(text["rawsize"], text["vsize"])]

    lit = data.find(ANCHOR)
    if lit < 0:
        print("anchor literal not found")
        return 1
    lit_va = image_base + off_to_rva(sections, lit)
    print(f"anchor literal va={lit_va:#x}")

    refs = disp_scan(text_raw, text["vaddr"], {lit_va}, image_base)
    if not refs:
        print("no reference to the anchor literal")
        return 1

    for off, tgt, extra in refs:
        site_va = image_base + text["vaddr"] + off
        site_rva = site_va - image_base
        print(f"\nlea site va={site_va:#x}")

        lo = max(0, site_rva - text["vaddr"] - WINDOW_BACK)
        hi = min(len(text_raw) - 4, site_rva - text["vaddr"] + WINDOW_FWD)
        counts: dict[int, list[int]] = {}
        for i in range(lo, hi):
            if text_raw[i] != 0xE8:
                continue
            rel = struct.unpack_from("<i", text_raw, i + 1)[0]
            call_va = image_base + text["vaddr"] + i
            callee = call_va + 5 + rel
            callee_rva = callee - image_base
            if callee_rva not in begins:
                continue
            counts.setdefault(callee_rva, []).append(call_va)

        for callee_rva, sites in sorted(counts.items(), key=lambda kv: -len(kv[1])):
            callee_va = image_base + callee_rva
            first = text_raw[callee_rva - text["vaddr"] : callee_rva - text["vaddr"] + 16]
            print(
                f"  candidate {callee_va:#x}  calls={len(sites)}"
                f"  at [{', '.join(f'{s:#x}' for s in sites)}]"
                f"  prologue={first[:8].hex(' ')}"
            )
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print("usage: locate_gate.py FILE", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1]))
