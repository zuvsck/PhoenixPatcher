import json, sqlite3
db = r"C:\Users\zuvis\AppData\Local\Discord-PhoenixData\store\1582074567252250720\cache.sqlite"
con = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
row = con.execute("SELECT v FROM meta WHERE k='me'").fetchone()
if row:
    me = json.loads(row[0].decode())
    print({k: me.get(k) for k in ("id","username","premium_type","flags")})
else:
    print("no me row")
con.close()
