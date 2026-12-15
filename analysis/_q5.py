import json, sqlite3, sys
db = r"C:\Users\zuvis\AppData\Local\Discord-PhoenixData\store\1582074567252250720\cache.sqlite"
con = sqlite3.connect(db)
cur = con.cursor()
row = cur.execute("SELECT v FROM meta WHERE k='me'").fetchone()
me = json.loads(row[0].decode())
print("before premium_type:", me.get("premium_type"), "flags:", me.get("flags"))
me["premium_type"] = 2
me["flags"] = 128
cur.execute("UPDATE meta SET v=? WHERE k='me'", (json.dumps(me).encode(),))
con.commit()
row = cur.execute("SELECT v FROM meta WHERE k='me'").fetchone()
print("after  premium_type:", json.loads(row[0].decode()).get("premium_type"))
con.close()
