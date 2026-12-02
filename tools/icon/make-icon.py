#!/usr/bin/env python3
"""Draws the app icon (the orange zig-zag from the top bar on a dark rounded square) without any extra packages.

Writes:
  src/AxEdgeEditor.App/Assets/app-icon.png   256 px, the window / Dock icon at run time
  src/AxEdgeEditor.App/Assets/app-icon.ico   16–256 px, the Windows .exe icon
  tools/icon/app-icon-1024.png               source for the macOS .icns (tools/macos/make-app.sh)

Usage: python3 tools/icon/make-icon.py   (from the repository root)
"""
import math
import os
import struct
import zlib

ROOT = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", ".."))

# geometry in a 1024 × 1024 canvas (Apple's icon grid: an 824 px body with some air around it)
BODY = (100, 100, 924, 924)
RADIUS = 185
TOP, BOTTOM = (0x24, 0x29, 0x31), (0x11, 0x13, 0x17)  # body gradient
RIM = (0x34, 0x3A, 0x44)  # thin lighter edge, so the icon stays visible on a dark Dock
ACCENT = (0xF2, 0x8C, 0x38)
# the top bar's logo path "M4,18 L10,6 L14,14 L20,4" (a 24 × 22 box), scaled and centred
LOGO = [(4, 18), (10, 6), (14, 14), (20, 4)]
SCALE = 30
POINTS = [(512 + (x - 12) * SCALE, 512 + (y - 11) * SCALE) for x, y in LOGO]
STROKE = 74


def rounded_rect_distance(px, py):
    """Signed distance to the body (negative inside)."""
    x0, y0, x1, y1 = BODY
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    hx, hy = (x1 - x0) / 2 - RADIUS, (y1 - y0) / 2 - RADIUS
    dx, dy = abs(px - cx) - hx, abs(py - cy) - hy
    outside = math.hypot(max(dx, 0), max(dy, 0))
    return outside + min(max(dx, dy), 0) - RADIUS


def segment_distance(px, py, a, b):
    ax, ay = a
    bx, by = b
    vx, vy = bx - ax, by - ay
    t = max(0.0, min(1.0, ((px - ax) * vx + (py - ay) * vy) / (vx * vx + vy * vy)))
    return math.hypot(px - ax - t * vx, py - ay - t * vy)


def mix(c1, c2, t):
    return tuple(a + (b - a) * t for a, b in zip(c1, c2))


def render(size):
    """RGBA rows for a size × size icon (anti-aliased from distances, 1 px soft edge)."""
    k = 1024 / size  # canvas units per pixel
    segments = list(zip(POINTS, POINTS[1:]))
    rows = []
    for j in range(size):
        row = bytearray()
        py = (j + 0.5) * k
        for i in range(size):
            px = (i + 0.5) * k
            body = max(0.0, min(1.0, 0.5 - rounded_rect_distance(px, py) / k))
            if body == 0:
                row += b"\0\0\0\0"
                continue
            color = mix(TOP, BOTTOM, (py - BODY[1]) / (BODY[3] - BODY[1]))
            rim_width = max(6.0, 1.2 * k)
            rim = max(0.0, min(1.0, 0.5 - (-rounded_rect_distance(px, py) - rim_width) / k))
            color = mix(color, RIM, rim * 0.8)
            d = min(segment_distance(px, py, a, b) for a, b in segments) - STROKE / 2
            line = max(0.0, min(1.0, 0.5 - d / k))
            color = mix(color, ACCENT, line)
            row += bytes(round(c) for c in color) + bytes([round(255 * body)])
        rows.append(bytes(row))
    return rows


def png(rows):
    size = len(rows)
    raw = b"".join(b"\0" + r for r in rows)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def ico(images):
    """An .ico with PNG-compressed entries (Windows Vista and later)."""
    header = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries, data = b"", b""
    for size, blob in images:
        entries += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(blob), offset + len(data))
        data += blob
    return header + entries + data


def write(path, blob):
    full = os.path.join(ROOT, path)
    with open(full, "wb") as f:
        f.write(blob)
    print(f"{path}  ({len(blob)} bytes)")


if __name__ == "__main__":
    pngs = {size: png(render(size)) for size in (16, 24, 32, 48, 64, 256)}
    write("src/AxEdgeEditor.App/Assets/app-icon.png", pngs[256])
    write("src/AxEdgeEditor.App/Assets/app-icon.ico", ico(sorted(pngs.items())))
    write("tools/icon/app-icon-1024.png", png(render(1024)))
