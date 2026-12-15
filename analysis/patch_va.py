#!/usr/bin/env python3
"""Overwrite bytes at a virtual address in a PE file, with verification.

The original bytes are checked before writing, so a mismatched build fails loudly
instead of corrupting code. --check reports without touching the file.
"""
import sys
from pathlib import Path

from find_refs import parse_pe, rva_to_off


def main(path: str, va_s: str, original_hex: str, new_hex: str, check_only: bool) -> int:
    data = bytearray(Path(path).read_bytes())
    image_base, sections = parse_pe(bytes(data))
    va = int(va_s, 0)
    off = rva_to_off(sections, va - image_base)
    if off is None:
        print(f"VA {va:#x} does not map to file data", file=sys.stderr)
        return 1

    original = bytes.fromhex(original_hex)
    new = bytes.fromhex(new_hex)
    if len(new) > len(original):
        print("replacement is longer than the region it replaces", file=sys.stderr)
        return 1
    new = new.ljust(len(original), b"\x90")

    current = bytes(data[off : off + len(original)])
    print(f"file offset {off:#x}")
    print(f"  current  {current.hex(' ')}")
    print(f"  expected {original.hex(' ')}")
    print(f"  write    {new.hex(' ')}")

    if current == new:
        print("already patched")
        return 0
    if current != original:
        print("MISMATCH: file does not hold the expected original bytes", file=sys.stderr)
        return 1
    if check_only:
        print("check only, nothing written")
        return 0

    data[off : off + len(new)] = new
    Path(path).write_bytes(bytes(data))
    print("patched")
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 5:
        print(
            "usage: patch_va.py FILE VA ORIGINAL_HEX NEW_HEX [--check]",
            file=sys.stderr,
        )
        raise SystemExit(2)
    raise SystemExit(
        main(
            sys.argv[1],
            sys.argv[2],
            sys.argv[3],
            sys.argv[4],
            "--check" in sys.argv[5:],
        )
    )
