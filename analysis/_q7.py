import re
from pathlib import Path
p = r"C:\Users\zuvis\AppData\Local\Discord\phoenix-2.0.101497\Discord.exe"
data = Path(p).read_bytes()
needle = b"This account does not have access to Phoenix"
off = data.find(needle)
print(f"file offset {off:#x}")
start = max(0, off - 900)
end = min(len(data), off + 900)
chunk = data[start:end]
for m in re.finditer(rb"[\x20-\x7e]{6,}", chunk):
    print(f"{start + m.start():#010x}  {m.group().decode('ascii')}")
