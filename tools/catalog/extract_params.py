"""Extract effect type names and parameter-name columns from the AX-Edge Parameter Guide.

Usage: python extract_params.py <pdf> <first_page> <last_page> <type-regex>
Prints JSON {type_number: {"name":..., "parameters":[...]}} to stdout.
"""
import json
import re
import sys

import pdfplumber

pdf_path, first, last, header_re = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4]
HEADER = re.compile(header_re)

def lines_of(words):
    """Group words into lines by their top coordinate."""
    rows = []
    for w in sorted(words, key=lambda w: (round(w["top"]), w["x0"])):
        if rows and abs(rows[-1]["top"] - w["top"]) < 3:
            rows[-1]["words"].append(w)
        else:
            rows.append({"top": w["top"], "words": [w]})
    for r in rows:
        r["words"].sort(key=lambda w: w["x0"])
        r["text"] = " ".join(w["text"] for w in r["words"])
        r["x0"] = r["words"][0]["x0"]
        r["bold"] = any("Bold" in w.get("fontname", "") for w in r["words"])
        r["size"] = max(w.get("size", 0) for w in r["words"])
    return rows

result = {}
current = None
with pdfplumber.open(pdf_path) as pdf:
    for pno in range(first, last + 1):
        page = pdf.pages[pno - 1]
        words = page.extract_words(extra_attrs=["fontname", "size"])
        mid = page.width / 2
        for half in (lambda w: w["x0"] < mid, lambda w: w["x0"] >= mid):
            hw = [w for w in words if half(w)]
            rows = lines_of(hw)
            col = None  # (x_from, x_to) of the parameter-name column of the current table
            depth = 0
            for r in rows:
                m = HEADER.match(r["text"])
                if m and r["size"] >= 10:
                    key = m.group(1)
                    current = int(key) if key.isdigit() else key
                    name = m.group(2).strip() if m.lastindex and m.lastindex >= 2 else key
                    result[current] = {"name": name, "parameters": []}
                    col = None
                    depth = 0
                    continue
                # table header row: "Parameter Value Explanation"
                pw = [w for w in r["words"] if w["text"] == "Parameter"]
                vw = [w for w in r["words"] if w["text"] == "Value"]
                if pw:
                    x_to = vw[0]["x0"] - 2 if vw else pw[0]["x0"] + 105
                    col = (pw[0]["x0"] - 3, x_to)
                    depth = 0
                    continue
                if col is None or current is None:
                    continue
                # words inside the name column on this line
                cw = [w for w in r["words"] if col[0] <= w["x0"] < col[1]]
                if not cw:
                    continue
                text = " ".join(w["text"] for w in cw)
                if re.fullmatch(r"\d+", text):  # page numbers
                    continue
                # strip parenthesised long names, possibly spanning lines
                out = []
                for ch in text:
                    if ch == "(":
                        depth += 1
                    elif ch == ")":
                        depth = max(depth - 1, 0)
                    elif depth == 0:
                        out.append(ch)
                name = "".join(out).strip()
                if name:
                    result[current]["parameters"].append(name)

with open(sys.argv[5], "w", encoding="utf-8") as f:
    json.dump(result, f, ensure_ascii=False, indent=1)
