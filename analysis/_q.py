import sqlite3, sys
p = r"analysis\store-copy\cache.sqlite"
con = sqlite3.connect(f"file:{p}?mode=ro", uri=True)
cur = con.cursor()
print("=== meta keys ===")
for (k,) in cur.execute("SELECT k FROM meta ORDER BY k"):
    print(" ", k)
print("=== prefs keys ===")
for (k,) in cur.execute("SELECT k FROM prefs ORDER BY k"):
    print(" ", k)
con.close()
