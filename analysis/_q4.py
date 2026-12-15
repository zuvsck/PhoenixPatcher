import json, sqlite3
for tag in ("canary","stable","dev"):
    p = rf"analysis\stores\{tag}.sqlite"
    con = sqlite3.connect(f"file:{p}?mode=ro", uri=True)
    try:
        v = con.execute("SELECT v FROM meta WHERE k='me'").fetchone()
        me = json.loads(v[0].decode()) if v else None
        print(tag, "->", {k: me.get(k) for k in ("id","username","global_name","premium_type","flags") if me})
    except Exception as e:
        print(tag, "err", e)
    con.close()
