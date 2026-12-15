#!/usr/bin/env python3
"""Locate code references to a byte string inside a PE image.

Rust keeps literals in .rdata and reaches them two ways: a direct RIP-relative
lea, or a &str descriptor in a static table holding the literal's address. Both
paths are resolved — direct displacements first, then pointer slots that hold
the literal VA, then displacements aimed at those slots.

The displacement scan is vectorised over .text. A pure-Python loop over ~100 MB
takes minutes; numpy takes a second.
"""
import struct
import sys
from pathlib import Path

REX_W = (0x48, 0x49, 0x4C, 0x4D)


def parse_pe(data: bytes):
    if data[:2] != b"MZ":
        raise SystemExit("not a PE")
    e_lfanew = struct.unpack_from("<I", data, 0x3C)[0]
    if data[e_lfanew : e_lfanew + 4] != b"PE\0\0":
        raise SystemExit("bad PE signature")
    coff = e_lfanew + 4
    num_sections = struct.unpack_from("<H", data, coff + 2)[0]
    size_opt = struct.unpack_from("<H", data, coff + 16)[0]
    opt = coff + 20
    magic = struct.unpack_from("<H", data, opt)[0]
    if magic == 0x20B:
        image_base = struct.unpack_from("<Q", data, opt + 24)[0]
    elif magic == 0x10B:
        image_base = struct.unpack_from("<I", data, opt + 28)[0]
    else:
        raise SystemExit(f"unknown optional header magic {magic:#x}")
    sect = opt + size_opt
    sections = []
    for i in range(num_sections):
        off = sect + i * 40
        name = data[off : off + 8].rstrip(b"\0").decode("latin-1")
        vsize, vaddr, rawsize, rawptr = struct.unpack_from("<IIII", data, off + 8)
        sections.append(
            dict(
                name=name,
                vaddr=vaddr,
                vsize=vsize,
                rawsize=rawsize,
                rawptr=rawptr,
            )
        )
    return image_base, sections


def off_to_rva(sections, off: int):
    for s in sections:
        span = max(s["rawsize"], 0)
        if s["rawptr"] <= off < s["rawptr"] + span:
            return s["vaddr"] + (off - s["rawptr"])
    return None


def rva_to_off(sections, rva: int):
    for s in sections:
        if s["vaddr"] <= rva < s["vaddr"] + max(s["vsize"], s["rawsize"]):
            delta = rva - s["vaddr"]
            if delta < s["rawsize"]:
                return s["rawptr"] + delta
    return None


def find_all(hay: bytes, needle: bytes):
    start = 0
    while True:
        i = hay.find(needle, start)
        if i < 0:
            return
        yield i
        start = i + 1


def disp_scan(text: bytes, text_rva: int, targets: set[int], image_base: int):
    """Return (file_off_in_text, target_va) for RIP-relative operands."""
    import numpy as np

    buf = np.frombuffer(text, dtype=np.uint8)
    n = buf.size
    if n < 8:
        return []
    # A RIP-relative operand is REX(.W) + opcode + ModRM with mod=00, rm=101.
    # The displacement is relative to the end of the instruction, which is
    # 7 bytes for every form that carries no SIB or immediate.
    rex = np.isin(buf[:-7], np.array(REX_W, dtype=np.uint8))
    modrm = (buf[2 : n - 5] & 0xC7) == 0x05
    cand = np.flatnonzero(rex & modrm)
    if cand.size == 0:
        return []
    disp = (
        buf[cand[:, None] + np.arange(3, 7)]
        .copy()
        .view("<i4")
        .reshape(-1)
        .astype(np.int64)
    )
    end_va = image_base + text_rva + cand.astype(np.int64) + 7
    tgt_set = np.fromiter(targets, dtype=np.int64, count=len(targets))
    out = []
    # The displacement is relative to the end of the instruction. Forms that
    # carry a trailing imm8 (cmp [rip+d], 0) end one byte later than the
    # displacement does, so both bases are tested.
    for extra in (0, 1):
        tgt = end_va + extra + disp
        wanted = np.isin(tgt, tgt_set)
        out.extend(
            (int(c), int(t), extra) for c, t in zip(cand[wanted], tgt[wanted])
        )
    return out


def main(path: str, needles: list[str]) -> int:
    data = Path(path).read_bytes()
    image_base, sections = parse_pe(data)
    text = next((s for s in sections if s["name"] == ".text"), None)
    if text is None:
        raise SystemExit("no .text section")

    print(f"image_base={image_base:#x}")
    for s in sections:
        print(
            f"  {s['name']:<8} va={s['vaddr']:#010x} vsize={s['vsize']:#010x} "
            f"raw={s['rawptr']:#010x} rawsize={s['rawsize']:#010x}"
        )

    for needle in needles:
        nb = needle.encode()
        print(f"\n===== {needle}")
        for off in find_all(data, nb):
            rva = off_to_rva(sections, off)
            if rva is None:
                continue
            va = image_base + rva
            print(f"  literal file={off:#x} rva={rva:#x} va={va:#x}")

            # Level 2: pointer slots anywhere in the image holding this VA.
            slot = struct.pack("<Q", va)
            slots = []
            for soff in find_all(data, slot):
                srva = off_to_rva(sections, soff)
                if srva is None:
                    continue
                slots.append(image_base + srva)
                print(f"    slot file={soff:#x} va={image_base + srva:#x}")

            targets = {va} | set(slots)
            text_raw = data[
                text["rawptr"] : text["rawptr"] + min(text["rawsize"], text["vsize"])
            ]
            hits = disp_scan(text_raw, text["vaddr"], targets, image_base)
            for coff, tgt, extra in hits[:40]:
                site_va = image_base + text["vaddr"] + coff
                note = " (imm8 form)" if extra else ""
                print(f"    ref site va={site_va:#x} -> {tgt:#x}{note}")
            if len(hits) > 40:
                print(f"    ... {len(hits) - 40} more refs")
            if not hits:
                print("    no RIP-relative ref found")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("usage: find_refs.py FILE NEEDLE [NEEDLE...]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1], sys.argv[2:]))
