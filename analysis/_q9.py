import numpy as np, struct, sys
sys.path.insert(0, "analysis")
from find_refs import disp_scan

image_base = 0x140000000
text_rva = 0x1000
# instruction at text offset 0x100: lea rcx, [rip+disp]  -> 48 8D 0D disp32
site = 0x100
target_va = 0x15308222c
insn_end_va = image_base + text_rva + site + 7
disp = target_va - insn_end_va
buf = bytearray(0x400)
buf[site:site+7] = b"\x48\x8D\x0D" + struct.pack("<i", disp)
print("disp:", hex(disp & 0xffffffff), "fits int32:", -2**31 <= disp < 2**31)
hits = disp_scan(bytes(buf), text_rva, {target_va}, image_base)
print("hits:", [(hex(c), hex(t), e) for c, t, e in hits])

# now the real thing, but report raw candidate counts so we can see where it dies
from pathlib import Path
data = Path(r"C:\Users\zuvis\AppData\Local\Discord\phoenix-2.0.101497\Discord.exe").read_bytes()
text_raw = data[0x400:0x400+0x13080176]
b = np.frombuffer(text_raw, dtype=np.uint8)
n = b.size
rex = np.isin(b[:-7], np.array((0x48,0x49,0x4C,0x4D), dtype=np.uint8))
modrm = (b[1:n-6] & 0xC7) == 0x05
print("text bytes:", n, "rex count:", int(rex.sum()), "modrm count:", int(modrm.sum()), "both:", int((rex&modrm).sum()))
print("first 8 bytes of text:", text_raw[:8].hex())
