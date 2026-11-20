"""Analysiert eine FM27-TableFactory (z. B. PlayerTableFactory): Struktur + Spaltenliste.

Aufruf: python -I table_columns.py <bundle-ordner> <factory-name> <out.json>
Schreibt den vollständigen Typetree nach out.json und druckt eine Übersicht.
"""
import json
import os
import sys

import UnityPy

root, wanted, out = sys.argv[1:4]
bundle = next(f for f in os.listdir(root) if f.startswith("ui-tablefactories"))
env = UnityPy.load(os.path.join(root, bundle))
tree = None
for obj in env.objects:
    if obj.type.name != "MonoBehaviour":
        continue
    try:
        t = obj.read_typetree()
    except Exception:  # noqa: BLE001
        continue
    if t.get("m_Name") == wanted:
        tree = t
        break

with open(out, "w", encoding="utf-8") as fh:
    json.dump(tree, fh, indent=1, ensure_ascii=False, default=str)


def shape(v, depth=0, maxdepth=3):
    pad = "  " * depth
    if isinstance(v, dict):
        for k, x in v.items():
            if isinstance(x, (dict, list)):
                n = len(x)
                print(f"{pad}{k}: {'{}' if isinstance(x, dict) else '[]'} ({n})")
                if depth < maxdepth:
                    shape(x if isinstance(x, dict) else (x[0] if x else {}), depth + 1, maxdepth)
            else:
                print(f"{pad}{k}: {json.dumps(x, default=str)[:80]}")


print("== Struktur (Top-Level, erstes Element von Listen)")
shape(tree, 0, 3)
