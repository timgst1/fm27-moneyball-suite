"""Zeigt die Typetree-Felder eines StyleSheet-Objekts. Nur lesend.

Aufruf: python -I peek_stylesheet.py <bundle> <name>
"""
import sys
import json

import UnityPy

env = UnityPy.load(sys.argv[1])
for obj in env.objects:
    if obj.type.name != "MonoBehaviour":
        continue
    tree = obj.read_typetree()
    if tree.get("m_Name") != sys.argv[2]:
        continue
    summary = {}
    for k, v in tree.items():
        if isinstance(v, list):
            summary[k] = f"list[{len(v)}] first={json.dumps(v[:2], default=str)[:400]}"
        else:
            summary[k] = json.dumps(v, default=str)[:200]
    for k, v in summary.items():
        print(f"{k}: {v}")
    break
