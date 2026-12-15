import sqlite3, json
p = r"analysis\store-copy\cache.sqlite"
con = sqlite3.connect(f"file:{p}?mode=ro", uri=True)
cur = con.cursor()
row = cur.execute("SELECT v FROM meta WHERE k='experiments'").fetchone()
if not row:
    print("no experiments row"); raise SystemExit
raw = row[0]
print("type:", type(raw), "len:", len(raw))
txt = raw.decode("utf-8", "replace") if isinstance(raw, (bytes, bytearray)) else str(raw)
print(txt[:3000])
print("\n--- phoenix mentions ---")
low = txt.lower()
import re
for m in re.finditer(r"phoenix", low):
    print(txt[max(0,m.start()-120):m.start()+120].replace("\n"," "))
con.close()
