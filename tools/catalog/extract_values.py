"""Like extract_params.py, but also captures the Value-column text of each parameter row.

Usage: python extract_values.py <pdf> <first> <last> <header-regex> <out.json>
Output: {type: {"name":..., "parameters":[{"name":..., "value":...}, ...]}}
"""
import json
import re
import sys

import pdfplumber

pdf_path, first, last, header_re, out_path = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4], sys.argv[5]
HEADER = re.compile(header_re)


def lines_of(words):
    rows = []
    for w in sorted(words, key=lambda w: (round(w["top"]), w["x0"])):
        if rows and abs(rows[-1]["top"] - w["top"]) < 3:
            rows[-1]["words"].append(w)
        else:
            rows.append({"top": w["top"], "words": [w]})
    for r in rows:
        r["words"].sort(key=lambda w: w["x0"])
        r["text"] = " ".join(w["text"] for w in r["words"])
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
            rows = lines_of([w for w in words if half(w)])
            name_col = value_col = None
            depth = 0
            entries = []  # (top, name) for this table in this column

            hedges = [e for e in page.horizontal_edges if (e["x1"] - e["x0"]) > 8]

            def bounds(a, b):
                """Row boundaries (tops) of edges that cross the column [a, b)."""
                return sorted({round(e["top"], 1) for e in hedges if e["x0"] <= a + 6 and e["x1"] >= b - 6})

            def band(bs, y):
                lo = max([t for t in bs if t <= y + 1], default=None)
                hi = min([t for t in bs if t > y + 1], default=None)
                return lo, hi

            def flush():
                if not entries or current is None:
                    return
                nb = bounds(name_col[0] + 3, name_col[1])
                vb = bounds(value_col[0] + 2, value_col[1])
                for i, (top, name) in enumerate(entries):
                    lo, hi = band(nb, top)
                    if lo is None or hi is None:
                        text = ""
                    else:
                        vlo, vhi = band(vb, (lo + hi) / 2)
                        if vlo is None or vhi is None:
                            vlo, vhi = lo, hi
                        ws = [w for w in words if value_col[0] <= w["x0"] < value_col[1] and vlo - 1 <= w["top"] < vhi - 1]
                        ws.sort(key=lambda w: (round(w["top"]), w["x0"]))
                        text = " ".join(w["text"] for w in ws)
                    result[current]["parameters"].append({"name": name, "value": re.sub(r"\s+", " ", text).strip()})
                entries.clear()

            for idx, r in enumerate(rows):
                m = HEADER.match(r["text"])
                if m and r["size"] >= 10:
                    flush()
                    key = m.group(1)
                    current = int(key) if key.isdigit() else key
                    name = m.group(2).strip() if m.lastindex and m.lastindex >= 2 else key
                    result[current] = {"name": name, "parameters": []}
                    name_col = value_col = None
                    depth = 0
                    continue
                pw = [w for w in r["words"] if w["text"] == "Parameter"]
                vw = [w for w in r["words"] if w["text"] == "Value"]
                ew = [w for w in r["words"] if w["text"] == "Explanation"]
                if pw:
                    flush()
                    x_to = vw[0]["x0"] - 2 if vw else pw[0]["x0"] + 105
                    name_col = (pw[0]["x0"] - 3, x_to)
                    value_col = (x_to, ew[0]["x0"] - 2 if ew else x_to + 120)
                    depth = 0
                    continue
                if name_col is None or current is None:
                    continue
                cw = [w for w in r["words"] if name_col[0] <= w["x0"] < name_col[1]]
                if not cw:
                    continue
                text = " ".join(w["text"] for w in cw)
                if re.fullmatch(r"\d+", text):
                    continue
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
                    entries.append((r["top"], name))
            flush()

with open(out_path, "w", encoding="utf-8") as f:
    json.dump(result, f, ensure_ascii=False, indent=1)
