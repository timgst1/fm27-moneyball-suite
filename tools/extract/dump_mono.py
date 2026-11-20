"""Gibt den Typetree eines MonoBehaviour (nach Name) als JSON aus. Nur lesend.

Aufruf: python -I dump_mono.py <bundle-ordner> <bundle-muster> <objektname> [max-zeichen]
"""
import fnmatch
import json
import os
import sys

import UnityPy

root, pattern, wanted = sys.argv[1:4]
limit = int(sys.argv[4]) if len(sys.argv) > 4 else 20000

for name in sorted(os.listdir(root)):
    if not fnmatch.fnmatch(name, pattern):
        continue
    env = UnityPy.load(os.path.join(root, name))
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        try:
            tree = obj.read_typetree()
        except Exception:  # noqa: BLE001
            continue
        if tree.get("m_Name") != wanted:
            continue
        try:
            script = obj.read().m_Script.read().m_ClassName
        except Exception:  # noqa: BLE001
            script = "?"
        print(f"== {name} :: {wanted} (script={script}, pathid={obj.path_id})")
        text = json.dumps(tree, indent=1, default=str, ensure_ascii=False)
        print(text[:limit])
        if len(text) > limit:
            print(f"... ({len(text)} Zeichen gesamt)")
