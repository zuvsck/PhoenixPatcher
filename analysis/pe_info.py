#!/usr/bin/env python3
"""Print PE section table, and optionally raw-dump resource blobs."""
import struct
import sys
from pathlib import Path


def main(path: str) -> int:
    d = Path(path).read_bytes()
    e = struct.unpack_from("<I", d, 0x3C)[0]
    if d[e:e + 4] != b"PE\0\0":
        print("not a PE", file=sys.stderr)
        return 2
    machine, nsec = struct.unpack_from("<HH", d, e + 4)
    soh = struct.unpack_from("<H", d, e + 20)[0]
    magic = struct.unpack_from("<H", d, e + 24)[0]
    print(f"machine=0x{machine:04X} sections={nsec} optmagic=0x{magic:04X} sizeofheaders=0x{struct.unpack_from('<I', d, e + 24 + 60)[0]:X}")
    s = e + 24 + soh
    for i in range(nsec):
        name = d[s + i * 40:s + i * 40 + 8].rstrip(b"\0").decode("latin-1")
        vs, va, rs, ro = struct.unpack_from("<IIII", d, s + i * 40 + 8)
        print(f"{name:10} vaddr=0x{va:08X} vsize=0x{vs:08X} raw=0x{rs:08X} off=0x{ro:08X}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print("usage: pe_info.py FILE", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1]))
