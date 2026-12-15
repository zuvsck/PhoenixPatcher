#!/usr/bin/env python3
"""Inspect a copied Discord phoenix cache.sqlite for gate-related keys."""
import sqlite3
import sys
from pathlib import Path


def main(path: str, needles: list[str]) -> int:
    p = Path(path)
    if not p.exists():
        print(f"missing {p}", file=sys.stderr)
        return 2
    con = sqlite3.connect(f"file:{p}?mode=ro", uri=True)
    cur = con.cursor()
    cur.execute("SELECT name, sql FROM sqlite_master WHERE type='table'")
    tables = cur.fetchall()
    print(f"tables: {[t[0] for t in tables]}\n")
    low = [n.lower() for n in needles]
    for name, sql in tables:
        print(f"--- {name} ---")
        print(sql)
        try:
            cur.execute(f'SELECT * FROM "{name}" LIMIT 3')
            cols = [d[0] for d in cur.description]
            print("cols:", cols)
            for row in cur.fetchall():
                print("  row:", str(row)[:400])
        except sqlite3.Error as exc:
            print("  err:", exc)
        print()
        # dump any row whose text contains a needle
        try:
            cur.execute(f'SELECT * FROM "{name}"')
            cols = [d[0] for d in cur.description]
            for row in cur.fetchall():
                blob = " ".join("" if v is None else str(v) for v in row).lower()
                if any(n in blob for n in low):
                    print("  HIT:", str(dict(zip(cols, row)))[:500])
        except sqlite3.Error:
            pass
    con.close()
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("usage: sqlite_probe.py FILE NEEDLE [NEEDLE...]", file=sys.stderr)
        raise SystemExit(2)
    raise SystemExit(main(sys.argv[1], sys.argv[2:]))
