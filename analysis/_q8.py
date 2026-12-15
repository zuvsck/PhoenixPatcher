import json, sqlite3
def me(path):
    con = sqlite3.connect(f"file:{path}?mode=ro", uri=True)
    row = con.execute("SELECT v FROM meta WHERE k='me'").fetchone()
    con.close()
    return json.loads(row[0].decode()) if row else {}
a = me(r"analysis\stores\canary.sqlite")
b = me(r"analysis\stores\stable.sqlite")
keys = sorted(set(a) | set(b))
print(f"{'key':<28} {'canary(allowed)':<32} {'stable(blocked)'}")
print("-"*100)
for k in keys:
    va, vb = a.get(k, "<absent>"), b.get(k, "<absent>")
    sa, sb = json.dumps(va)[:30], json.dumps(vb)[:30]
    mark = "  " if va == vb else "!!"
    print(f"{mark} {k:<26} {sa:<32} {sb}")
