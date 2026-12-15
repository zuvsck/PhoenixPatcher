import json, sqlite3
def load(p):
    con = sqlite3.connect(f"file:{p}?mode=ro", uri=True)
    v = con.execute("SELECT v FROM meta WHERE k=%s" % "'experiments'").fetchone()[0]
    con.close()
    return json.loads(v.decode())
c = load(r"analysis\stores\canary.sqlite")
s = load(r"analysis\stores\stable.sqlite")
ck, sk = set(c["apex"]), set(s["apex"])
only_c = sorted(ck - sk)
print("apex only in canary:", len(only_c))
for k in only_c[:40]:
    print("  ", k, json.dumps(c["apex"][k]))
print("\napex only in stable:", len(sk - ck))
for k in sorted(sk - ck)[:10]:
    print("  ", k, json.dumps(s["apex"][k]))
print("\nuser sections equal?", c["user"] == s["user"])
print("canary user:", json.dumps(c["user"]))
print("stable user:", json.dumps(s["user"]))
