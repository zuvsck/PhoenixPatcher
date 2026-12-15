import re
import sys

path = sys.argv[1]
data = open(path, "rb").read()
print("size", len(data))

urls = sorted(set(m.group(0).decode("latin-1") for m in re.finditer(rb"https?://[ -~]{6,120}", data)))
for u in urls:
    print("URL", u)

keys = ("phoenix", "manifest", "download", "distribution", "install-state", "launcher_settings")
for m in re.finditer(rb"[ -~]{8,120}", data):
    s = m.group(0).decode("latin-1")
    low = s.lower()
    if any(k in low for k in keys):
        print("STR", s)
