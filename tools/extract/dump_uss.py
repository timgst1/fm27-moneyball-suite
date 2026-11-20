"""Rekonstruiert USS-Text aus den kompilierten Unity-StyleSheets der FM27-Bundles.

Nur lesend. Ausgabe nach <out>/<bundle>/<Name>.uss plus variables.tsv (alle Custom Properties).

Aufruf: python -I dump_uss.py <bundle-ordner> <muster> <out> [property-map.json]

property-map.json (optional): {"458752": "background-color", ...} – Mapping von
StylePropertyId auf USS-Namen. Ohne Mapping erscheint "-prop-<gruppe>-<index>".
"""
import fnmatch
import json
import os
import sys

import UnityPy

SEL_TYPES = {1: "*", 2: "", 3: ".", 4: ":", 5: ":", 6: "#"}
RELATION = {0: "", 1: " > ", 2: " "}
KEYWORDS = {0: "inherit", 1: "initial", 2: "auto", 3: "unset", 4: "true", 5: "false", 6: "none"}
UNITS = {0: "", 1: "px", 2: "%", 3: "s", 4: "ms", 5: "deg", 6: "grad", 7: "rad", 8: "turn"}
FUNCS = {1: "var", 2: "env", 3: "linear-gradient"}


def colour(c):
    r, g, b, a = (round(c[k] * 255) for k in ("r", "g", "b", "a"))
    if a == 255:
        return f"#{r:02x}{g:02x}{b:02x}"
    return f"rgba({r}, {g}, {b}, {round(c['a'], 3)})"


def num(f):
    return str(int(f)) if float(f).is_integer() else f"{f:.4g}"


class Sheet:
    def __init__(self, tree, propmap):
        self.t = tree
        self.propmap = propmap

    def value(self, v):
        t, i = v["m_ValueType"], v["valueIndex"]
        s = self.t
        if t == 1:
            return KEYWORDS.get(i, f"kw{i}")
        if t == 2:
            return num(s["floats"][i])
        if t == 3:
            d = s["dimensions"][i]
            return num(d["value"]) + UNITS.get(d["unit"], "?")
        if t == 4:
            return colour(s["colors"][i])
        if t == 5:
            return f'resource("{s["strings"][i]}")'
        if t == 6:
            return f"url(<asset {i}>)"
        if t in (7, 8):
            return s["strings"][i]
        if t == 9:
            return '"' + s["strings"][i] + '"'
        if t == 10:
            return FUNCS.get(i, f"fn{i}") + "("
        if t == 11:
            return ","
        if t == 12:
            return f"url(<scalable-image {i}>)"
        return f"<type{t}:{i}>"

    def values(self, vals):
        out, depth, args = [], [], []
        it = iter(vals)
        for v in it:
            text = self.value(v)
            if v["m_ValueType"] == 10:
                argc = int(self.t["floats"][next(it)["valueIndex"]])
                depth.append(argc)
                out.append(text)
                continue
            out.append(text)
            if depth:
                depth[-1] -= 1
                while depth and depth[-1] <= 0:
                    depth.pop()
                    out.append(")")
                    if depth:
                        depth[-1] -= 1
        # Kommas und Klammern zusammenziehen
        s = " ".join(out)
        return s.replace("( ", "(").replace(" )", ")").replace(" ,", ",")

    def prop_name(self, p):
        if p.get("m_CustomName"):
            return p["m_CustomName"]
        pid = p["m_Id"]
        return self.propmap.get(str(pid)) or f"-prop-{pid >> 16}-{pid & 0xFFFF}"

    def selector(self, cs):
        parts = []
        for sel in cs["m_Selectors"]:
            txt = "".join(SEL_TYPES.get(p["m_Type"], "?") + p["m_Value"] for p in sel["m_Parts"])
            parts.append(RELATION.get(sel["m_PreviousRelationship"], " ") + txt)
        return "".join(parts).strip()

    def render(self):
        lines = []
        for rule in self.t["m_Rules"]:
            sels = [self.selector(cs) for cs in rule.get("m_ComplexSelectors", [])]
            head = ",\n".join(sels) if sels else ":root"
            lines.append(head + " {")
            for p in rule["m_Properties"]:
                lines.append(f"    {self.prop_name(p)}: {self.values(p['m_Values'])};")
            lines.append("}\n")
        return "\n".join(lines)

    def variables(self):
        for rule in self.t["m_Rules"]:
            sels = [self.selector(cs) for cs in rule.get("m_ComplexSelectors", [])] or [":root"]
            for p in rule["m_Properties"]:
                if p.get("m_CustomName", "").startswith("--"):
                    yield sels[0], p["m_CustomName"], self.values(p["m_Values"])


def main():
    root, pattern, out = sys.argv[1:4]
    propmap = {}
    if len(sys.argv) > 4:
        with open(sys.argv[4], encoding="utf-8-sig") as fh:
            propmap = json.load(fh)
    os.makedirs(out, exist_ok=True)
    var_rows = []
    for name in sorted(os.listdir(root)):
        if not fnmatch.fnmatch(name, pattern):
            continue
        env = UnityPy.load(os.path.join(root, name))
        bdir = os.path.join(out, name.split("_assets_")[-1].replace(".bundle", "") or "root")
        for obj in env.objects:
            if obj.type.name != "MonoBehaviour":
                continue
            try:
                tree = obj.read_typetree()
            except Exception:  # noqa: BLE001
                continue
            if "m_Rules" not in tree:
                continue
            sheet = Sheet(tree, propmap)
            os.makedirs(bdir, exist_ok=True)
            fname = os.path.join(bdir, tree["m_Name"] + ".uss")
            with open(fname, "w", encoding="utf-8") as fh:
                fh.write(sheet.render())
            for sel, var, val in sheet.variables():
                var_rows.append((os.path.basename(bdir), tree["m_Name"], sel, var, val))
            print(f"{fname}  rules={len(tree['m_Rules'])}")
    with open(os.path.join(out, "variables.tsv"), "w", encoding="utf-8") as fh:
        fh.write("bundle\tsheet\tselector\tvariable\tvalue\n")
        for row in var_rows:
            fh.write("\t".join(row) + "\n")
    print(f"variables: {len(var_rows)}")


if __name__ == "__main__":
    main()
