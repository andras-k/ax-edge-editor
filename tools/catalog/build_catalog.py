"""Builds docs/effects.json (names + value specs) from the extracted Parameter Guide tables
and validates every value spec against a real backup. Specs that disagree with real data are dropped.

Usage: python build_catalog.py <scratch> <backup folder> <out json>
"""
import glob
import json
import os
import re
import sys
from collections import defaultdict

S, BACKUP, OUT = sys.argv[1], sys.argv[2], sys.argv[3]

NOTES = ["1/64T", "1/64", "1/32T", "1/32", "1/16T", "1/32.", "1/16", "1/8T", "1/16.", "1/8", "1/4T", "1/8.",
         "1/4", "1/2T", "1/4.", "1/2", "1/1T", "1/2.", "1/1", "2/1T", "1/1.", "2/1"]


def clean_name(n):
    return re.sub(r"\s0\s", " → ", n).strip()


def parse_value(text):
    t = text.strip()
    if "“Note”" in t or t.startswith("Note"):
        return {"t": "list", "items": NOTES}
    if t == "L64–63R":
        return {"t": "pan"}
    if t.startswith("D100: 0W"):
        return {"t": "bal"}
    m = re.fullmatch(r"([-+]?\d+(?:\.\d+)?)–([-+]?\d+(?:\.\d+)?)(?: \[([^\]]+)\])?", t)
    if m:
        lo, hi, unit = m.group(1), m.group(2), m.group(3) or ""
        one_dec = re.fullmatch(r"[-+]?\d+\.\d", lo) and re.fullmatch(r"[-+]?\d+\.\d", hi)
        if one_dec:
            # stored directly in tenths, signed (seen: -140 = -14.0 dB, -240 = -24.0 dB)
            return {"t": "lin", "a": 0, "step": 0.1, "rmin": round(float(lo) * 10), "rmax": round(float(hi) * 10),
                    "dec": 1, "unit": unit}
        if "." in lo or "." in hi:
            if lo == "0.05" and hi == "10.00":
                return {"t": "lin", "a": 0, "step": 0.05, "rmin": 1, "rmax": 200, "dec": 2, "unit": unit}
            return None  # non-linear / unknown resolution
        lo_i, hi_i = int(lo), int(hi)
        if unit in ("Hz", "kHz") and lo_i > 0:
            return None  # frequency ranges are indexes into a table the guide doesn't give
        if (lo_i, hi_i, unit) == (-24, 12, "dB"):
            # stored directly, signed (seen: -6, -2)
            return {"t": "lin", "a": 0, "step": 1, "rmin": -24, "rmax": 12, "dec": 0, "unit": unit, "sign": True}
        if lo_i >= 0:
            return {"t": "lin", "a": 0, "step": 1, "rmin": lo_i, "rmax": hi_i, "dec": 0, "unit": unit}
        step = 2 if (lo_i, hi_i, unit) == (-98, 98, "%") else 1
        return {"t": "lin", "a": lo_i, "step": step, "rmin": 0, "rmax": (hi_i - lo_i) // step, "dec": 0, "unit": unit,
                "sign": True}
    # comma separated list, optional unit on the end
    unit = ""
    um = re.search(r"\s*\[([^\]]+)\]$", t)
    if um:
        unit, t = um.group(1), t[:um.start()]
    items = [i.strip() for i in t.split(",") if i.strip()]
    # "ROOM1–3, HALL1–2, PLATE" → ROOM1, ROOM2, ROOM3, HALL1, HALL2, PLATE
    expanded = []
    for i in items:
        em = re.fullmatch(r"([A-Za-z\- ]+)(\d+)–(\d+)", i)
        if em:
            expanded += [f"{em.group(1)}{n}" for n in range(int(em.group(2)), int(em.group(3)) + 1)]
        else:
            expanded.append(i)
    items = expanded
    if len(items) >= 2 and not any("–" in i for i in items):
        return {"t": "list", "items": items, "unit": unit}
    return None


def clean_params(params):
    names, specs = [], []
    for p in params:
        n, v = p["name"], p["value"]
        if n.startswith("Asgn"):
            continue
        m = re.match(r"Step (\d\d)[–-](\d\d)$", n)
        if m:
            for i in range(int(m.group(1)), int(m.group(2)) + 1):
                names.append(f"Step {i:02d}")
                specs.append(parse_value(v))
            continue
        spec = parse_value(v)
        # merged table cells can hand the note list to a neighbouring row (e.g. "Dly Msec", "Trm Hz")
        if spec and spec.get("items") == NOTES and "Note" not in n:
            spec = None
        if spec and spec.get("items") == ["OFF", "ON"] and re.search(r"Msec|Hz|Note|Level|Time", n):
            spec = None
        names.append(n)
        specs.append(spec)
    for i in range(len(names) - 1):
        if names[i] == "EQ High" and names[i + 1] == "Frequency":
            names[i] = "EQ High Frequency"
            names.pop(i + 1)
            specs.pop(i + 1)
            break
    return names, specs


def load(f):
    return json.load(open(os.path.join(S, f), encoding="utf-8"))


cat = {"source": "Roland AX-Edge Parameter Guide (eng03): MFX/IFX p.40–77, Chorus p.32–33, Reverb p.34–35, Note list p.77. "
                  "Chorus/Reverb type 0 = OFF (inferred). Value specs: list = index into items; lin = a + raw*step for raw in "
                  "rmin..rmax; pan = L64..63R; bal = D/W balance. Specs that contradicted real unit data were removed.",
       "mfx": {}, "chorus": {"0": {"name": "OFF", "parameters": [], "values": []}},
       "reverb": {"0": {"name": "OFF", "parameters": [], "values": []}}}
for k, v in load("mfx_vals.json").items():
    names, specs = clean_params(v["parameters"])
    cat["mfx"][str(k)] = {"name": clean_name(v["name"]), "parameters": names, "values": specs}
for i, (k, v) in enumerate(load("chorus_vals.json").items(), 1):
    names, specs = clean_params(v["parameters"])
    cat["chorus"][str(i)] = {"name": clean_name(v["name"]), "parameters": names, "values": specs}
for i, (k, v) in enumerate(load("reverb_vals.json").items(), 1):
    names, specs = clean_params(v["parameters"])
    cat["reverb"][str(i)] = {"name": clean_name(v["name"]), "parameters": names, "values": specs}

# ---------- validate against real data ----------
def blocks(path):
    b = open(path, "rb").read()
    out, i = [], 0
    while i < len(b):
        j = b.index(0xF7, i)
        msg = b[i:j + 1]
        out.append((tuple(msg[8:12]), msg[12:-2]))
        i = j + 1
    return out


def nib(d, o):
    return ((d[o] & 15) << 12 | (d[o + 1] & 15) << 8 | (d[o + 2] & 15) << 4 | (d[o + 3] & 15)) - 32768


observed = defaultdict(set)  # (table, type, param index) -> raw values
for f in glob.glob(os.path.join(BACKUP, "programs", "*.syx")):
    bl = blocks(f)
    mfx_blocks = [bl[i][1] for i in (11, 12, 13, 14, 20)]  # MFX 1-4, IFX
    for x in mfx_blocks:
        for n in range(32):
            observed[("mfx", x[0], n)].add(nib(x, 0x10 + 4 * n))
    ch, rv = bl[21][1], bl[22][1]
    for n in range(20):
        observed[("chorus", ch[1], n)].add(nib(ch, 0x04 + 4 * n))
        observed[("reverb", rv[1], n)].add(nib(rv, 0x03 + 4 * n))
for f in glob.glob(os.path.join(BACKUP, "tones", "*.syx")):
    x = blocks(f)[1][1]  # Tone MFX
    for n in range(32):
        observed[("mfx", x[0], n)].add(nib(x, 0x10 + 4 * n))
sysb = blocks(os.path.join(BACKUP, "system.syx"))
ch, rv = sysb[2][1], sysb[3][1]
for n in range(20):
    observed[("chorus", ch[1], n)].add(nib(ch, 0x04 + 4 * n))
    observed[("reverb", rv[1], n)].add(nib(rv, 0x03 + 4 * n))


def raw_range(spec):
    if spec["t"] == "list":
        return 0, len(spec["items"]) - 1
    if spec["t"] == "pan":
        return 0, 127
    if spec["t"] == "bal":
        return 0, 100
    return spec["rmin"], spec["rmax"]


checked = dropped = 0
for table in ("mfx", "chorus", "reverb"):
    for k, info in cat[table].items():
        for n, spec in enumerate(info["values"]):
            if spec is None:
                continue
            vals = observed.get((table, int(k), n))
            if not vals:
                continue
            checked += 1
            lo, hi = raw_range(spec)
            bad = [v for v in vals if not lo <= v <= hi]
            if bad:
                dropped += 1
                print(f"DROP {table} {k} {info['name']} / {info['parameters'][n]}: spec {lo}..{hi}, seen {sorted(vals)[:8]}")
                info["values"][n] = None

total = sum(len(i["values"]) for t in ("mfx", "chorus", "reverb") for i in cat[t].values())
parsed = sum(1 for t in ("mfx", "chorus", "reverb") for i in cat[t].values() for s in i["values"] if s)
print(f"params {total}, with value spec {parsed}, validated against data {checked}, dropped {dropped}")
json.dump(cat, open(OUT, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
