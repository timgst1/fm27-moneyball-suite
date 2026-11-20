"""Listet Objekte (Typ, Name) in FM27-UI-Bundles auf. Nur lesend.

Aufruf: python -I survey_bundles.py <bundle-ordner> <namensmuster> [max]
"""
import sys
import fnmatch
import os
from collections import Counter

import UnityPy

root, pattern = sys.argv[1], sys.argv[2]
limit = int(sys.argv[3]) if len(sys.argv) > 3 else 40

for name in sorted(os.listdir(root)):
    if not fnmatch.fnmatch(name, pattern):
        continue
    env = UnityPy.load(os.path.join(root, name))
    types = Counter()
    samples = []
    for obj in env.objects:
        t = obj.type.name
        types[t] += 1
        if t in ("MonoBehaviour", "TextAsset") and len(samples) < limit:
            try:
                data = obj.read()
                nm = getattr(data, "m_Name", "") or ""
                script = ""
                if t == "MonoBehaviour":
                    try:
                        script = data.m_Script.read().m_ClassName
                    except Exception:
                        script = "?"
                samples.append(f"    {t:13} {script:28} {nm}")
            except Exception as e:  # noqa: BLE001
                samples.append(f"    {t} <read error {e}>")
    print(f"== {name}")
    print("   ", dict(types))
    print("\n".join(samples))
