#!/usr/bin/env python3
"""Resolve a virtual address to its PE function and disassemble around it.

.pdata holds RUNTIME_FUNCTION entries (begin, end, unwind) sorted by begin, so
the enclosing function of any code address is a binary search rather than a
heuristic scan. RIP-relative operands are annotated with the bytes they point
at, which turns a wall of lea/mov into readable string and vtable references.
"""
import bisect
import struct
import sys
from pathlib import Path

from capstone import CS_ARCH_X86, CS_MODE_64, Cs

from find_refs import parse_pe, rva_to_off


def load_pdata(data: bytes, sections):
    sec = next((s for s in sections if s["name"] == ".pdata"), None)
    if sec is None:
        raise SystemExit("no .pdata")
    raw = data[sec["rawptr"] : sec["rawptr"] + sec["rawsize"]]
    out = []
    for i in range(0, len(raw) - 11, 12):
        begin, end, unwind = struct.unpack_from("<III", raw, i)
        if begin == 0 and end == 0:
            continue
        out.append((begin, end, unwind))
    out.sort()
    return out


def containing(entries, rva: int):
    starts = [e[0] for e in entries]
    i = bisect.bisect_right(starts, rva) - 1
    if i < 0:
        return None
    begin, end, unwind = entries[i]
    if begin <= rva < end:
        return begin, end, unwind
    return None


def printable_at(data: bytes, sections, va: int, image_base: int, limit: int = 72):
    off = rva_to_off(sections, va - image_base)
    if off is None:
        return None
    chunk = data[off : off + limit]
    out = bytearray()
    for b in chunk:
        if 0x20 <= b <= 0x7E:
            out.append(b)
        else:
            break
    if len(out) < 4:
        return None
    return out.decode("ascii")


def main(path: str, sites: list[str]) -> int:
    data = Path(path).read_bytes()
    image_base, sections = parse_pe(data)
    entries = load_pdata(data, sections)
    text = next(s for s in sections if s["name"] == ".text")
    text_raw = data[text["rawptr"] : text["rawptr"] + text["rawsize"]]
    md = Cs(CS_ARCH_X86, CS_MODE_64)
    md.detail = False

    for site_s in sites:
        site = int(site_s, 0)
        rva = site - image_base
        fn = containing(entries, rva)
        print(f"\n===== site {site:#x}")
        if not fn:
            print("  no .pdata entry contains this address")
            continue
        begin, end, unwind = fn
        print(
            f"  function {image_base + begin:#x} .. {image_base + end:#x}"
            f"  size={end - begin}  unwind={image_base + unwind:#x}"
        )
        code = text_raw[begin - text["vaddr"] : end - text["vaddr"]]
        insns = list(md.disasm(code, image_base + begin))
        idx = next((i for i, ins in enumerate(insns) if ins.address == site), None)
        if idx is None:
            print("  site not on an instruction boundary")
            idx = min(range(len(insns)), key=lambda i: abs(insns[i].address - site))

        lo = max(0, idx - 45)
        hi = min(len(insns), idx + 45)
        if len(insns) <= 120:
            lo, hi = 0, len(insns)
        print(f"  {len(insns)} instructions, showing {lo}..{hi}")
        for i in range(lo, hi):
            ins = insns[i]
            mark = ">>" if i == idx else "  "
            note = ""
            if "rip" in ins.op_str:
                try:
                    disp = int(ins.op_str.split("[rip + ")[1].rstrip("]"), 16)
                    tgt = ins.address + ins.size + disp
                    s = printable_at(data, sections, tgt, image_base)
                    note = f'   ; {tgt:#x} "{s}"' if s else f"   ; {tgt:#x}"
                except (IndexError, ValueError):
                    pass
            print(f" {mark} {ins.address:#012x}  {ins.mnemonic:<8} {ins.op_str}{note}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("usage: func_at.py FILE ADDRESS [ADDRESS...]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1], sys.argv[2:]))
