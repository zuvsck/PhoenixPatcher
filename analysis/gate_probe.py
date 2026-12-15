import re
import struct
import sys

from capstone import Cs, CS_ARCH_X86, CS_MODE_64


class Pe:
    def __init__(self, path):
        with open(path, "rb") as handle:
            self.data = handle.read()
        d = self.data
        pe = struct.unpack_from("<I", d, 0x3C)[0]
        coff = pe + 4
        count = struct.unpack_from("<H", d, coff + 2)[0]
        opt_size = struct.unpack_from("<H", d, coff + 16)[0]
        opt = coff + 20
        magic = struct.unpack_from("<H", d, opt)[0]
        if magic == 0x20B:
            self.image_base = struct.unpack_from("<Q", d, opt + 24)[0]
        else:
            self.image_base = struct.unpack_from("<I", d, opt + 28)[0]

        self.sections = []
        table = opt + opt_size
        for i in range(count):
            o = table + i * 40
            name = d[o:o + 8].split(b"\0")[0].decode("latin-1")
            vsize, va, rawsize, rawptr = struct.unpack_from("<IIII", d, o + 8)
            self.sections.append(
                {"name": name, "va": va, "vsize": vsize, "raw": rawptr, "rawsize": rawsize}
            )

        self.spans = []
        pdata = self.section(".pdata")
        if pdata:
            end = min(len(d), pdata["raw"] + pdata["rawsize"])
            for o in range(pdata["raw"], end - 11, 12):
                begin, stop = struct.unpack_from("<II", d, o)
                if begin == 0 and stop == 0:
                    continue
                if stop <= begin:
                    continue
                self.spans.append((begin, stop))
            self.spans.sort()
        self.starts = set(b for b, _ in self.spans)

    def section(self, name):
        for s in self.sections:
            if s["name"] == name:
                return s
        return None

    def offset_to_rva(self, offset):
        for s in self.sections:
            if s["raw"] <= offset < s["raw"] + s["rawsize"]:
                return s["va"] + offset - s["raw"]
        return None

    def rva_to_offset(self, rva):
        for s in self.sections:
            span = max(s["vsize"], s["rawsize"])
            if not (s["va"] <= rva < s["va"] + span):
                continue
            delta = rva - s["va"]
            if delta >= s["rawsize"]:
                return None
            return s["raw"] + delta
        return None

    def enclosing(self, rva):
        lo, hi, best = 0, len(self.spans) - 1, None
        while lo <= hi:
            mid = (lo + hi) // 2
            if self.spans[mid][0] <= rva:
                best = self.spans[mid]
                lo = mid + 1
            else:
                hi = mid - 1
        if best and rva < best[1]:
            return best
        return None


LEA = re.compile(rb"[\x48\x49\x4c\x4d][\x8d][\x05\x0d\x15\x1d\x25\x2d\x35\x3d]")
ANCHOR = b"desktop_access_gate_blocked"
PATCHED = bytes([0xB8, 0x02, 0x00, 0x00, 0x00, 0xC3, 0x90, 0x90])


def prologue(pe, rva):
    off = pe.rva_to_offset(rva)
    if off is None:
        return "(outside)"
    return pe.data[off:off + 8].hex(" ")


def disassemble(pe, start_rva, stop_rva, limit=200):
    off = pe.rva_to_offset(start_rva)
    if off is None:
        return []
    length = min(stop_rva - start_rva, 4000)
    code = pe.data[off:off + length]
    md = Cs(CS_ARCH_X86, CS_MODE_64)
    md.detail = True
    rows = []
    for insn in md.disasm(code, pe.image_base + start_rva):
        rows.append(insn)
        if len(rows) >= limit:
            break
    return rows


def call_target(insn):
    for op in insn.operands:
        if op.type == 2:  # X86_OP_IMM
            return op.imm - BASE
    return None


BASE = 0


def probe(path, label):
    global BASE
    pe = Pe(path)
    BASE = pe.image_base
    print("=" * 78)
    print(label, "|", path)
    print("image base 0x%x  sections %d  pdata %d" % (pe.image_base, len(pe.sections), len(pe.spans)))

    hits = [m.start() for m in re.finditer(re.escape(ANCHOR), pe.data)]
    print("anchor hits:", len(hits))
    for hit in hits:
        rva = pe.offset_to_rva(hit)
        print("  anchor rva 0x%x" % rva)
        refs = []
        for m in LEA.finditer(pe.data):
            i = m.start()
            r = pe.offset_to_rva(i)
            if r is None:
                continue
            disp = struct.unpack_from("<i", pe.data, i + 3)[0]
            if pe.image_base + r + 7 + disp == pe.image_base + rva:
                refs.append(r)
        print("  lea refs:", ["0x%x" % r for r in refs])
        for ref in refs:
            host = pe.enclosing(ref)
            print("  ref 0x%x inside 0x%x..0x%x" % (ref, host[0], host[1]))
            print("  --- host function ---")
            for insn in disassemble(pe, host[0], host[1]):
                mark = ""
                target = call_target(insn)
                if target is not None:
                    mark = "   ; -> 0x%x start=%s %s" % (
                        target,
                        target in pe.starts,
                        prologue(pe, target),
                    )
                print("    0x%x  %-8s %s%s" % (insn.address - pe.image_base, insn.mnemonic, insn.op_str, mark))

            targets = set()
            for insn in disassemble(pe, host[0], host[1]):
                t = call_target(insn)
                if t is not None:
                    targets.add(t)

            for t in sorted(targets):
                if t not in pe.starts:
                    continue
                span = pe.enclosing(t)
                off = pe.rva_to_offset(t)
                head = pe.data[off:off + 8]
                if head.startswith(PATCHED):
                    print("\n  == candidate 0x%x  PATCHED  size %d" % (t, span[1] - span[0]))
                    continue
                print("\n  == candidate 0x%x  size %d  prologue %s" % (
                    t, span[1] - span[0], prologue(pe, t)))
                for insn in disassemble(pe, span[0], span[1], limit=28):
                    print("      0x%x  %-8s %s" % (insn.address - pe.image_base, insn.mnemonic, insn.op_str))


if __name__ == "__main__":
    probe(sys.argv[1], sys.argv[2])
