#!/usr/bin/env python3
"""Generates .ico files (16/32/48/256 px PNG frames) with the SimTraceHub "ST" mark. Standard library only.

Usage: make_icon.py <out.ico> [stroke hex color]   (default: the agent green)

The mark is the same geometry as the web logo (frontend/src/components/ui.tsx, viewBox "155 160 920 920"):
a closed track-like "S" loop plus the inner "7" stroke of the "T", on a dark rounded square.
"""
import math
import struct
import sys
import zlib

BG = (0x0D, 0x0F, 0x14)
BORDER = (0x6B, 0x70, 0x7A)
GREEN = (0x20, 0xE3, 0x9B)

VIEW_X, VIEW_Y, VIEW = 155.0, 160.0, 920.0
RADIUS = 150.0       # corner radius of the square, in view units
BORDER_W = 10.0
STROKE_W = 62.0      # thicker than the source art so it stays legible at 16 px


def cubic(p0, p1, p2, p3, n=24):
    out = []
    for i in range(1, n + 1):
        t = i / n
        mt = 1 - t
        out.append((mt ** 3 * p0[0] + 3 * mt * mt * t * p1[0] + 3 * mt * t * t * p2[0] + t ** 3 * p3[0],
                    mt ** 3 * p0[1] + 3 * mt * mt * t * p1[1] + 3 * mt * t * t * p2[1] + t ** 3 * p3[1]))
    return out


def arc(cx, cy, r, start_deg, sweep_deg, n=24):
    return [(cx + r * math.cos(math.radians(start_deg + sweep_deg * i / n)),
             cy + r * math.sin(math.radians(start_deg + sweep_deg * i / n))) for i in range(1, n + 1)]


def outer_loop():
    pts = [(300, 772), (700, 772)]
    pts += cubic(pts[-1], (740, 772), (760, 755), (768, 725))
    pts.append((812, 560))
    pts += cubic(pts[-1], (818, 540), (832, 530), (855, 530))
    pts.append((925, 530))
    pts += arc(925, 480, 50, 90, -180)
    pts.append((430, 430))
    pts += cubic(pts[-1], (375, 430), (345, 470), (345, 510))
    pts += cubic(pts[-1], (345, 560), (380, 600), (430, 600))
    pts.append((535, 600))
    pts += cubic(pts[-1], (560, 600), (572, 625), (572, 650))
    pts += cubic(pts[-1], (572, 680), (555, 700), (530, 700))
    pts.append((300, 700))
    pts += arc(300, 736, 36, 270, -180)
    return pts


SEGMENTS = []
for poly in (outer_loop(), [(450, 520), (715, 520), (655, 700)]):
    SEGMENTS += [(poly[i], poly[i + 1]) for i in range(len(poly) - 1)]


def seg_dist(px, py, a, b):
    ax, ay = a
    dx, dy = b[0] - ax, b[1] - ay
    ll = dx * dx + dy * dy
    t = 0.0 if ll == 0 else max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy) / ll))
    return math.hypot(px - (ax + t * dx), py - (ay + t * dy))


def rounded_rect_sdf(x, y):
    """Signed distance to the rounded square (negative inside)."""
    half = VIEW / 2
    qx = abs(x - (VIEW_X + half)) - (half - RADIUS)
    qy = abs(y - (VIEW_Y + half)) - (half - RADIUS)
    return math.hypot(max(qx, 0), max(qy, 0)) + min(max(qx, qy), 0) - RADIUS


def render(size, accent):
    unit = VIEW / size  # view units per pixel
    rows = []
    for py in range(size):
        row = bytearray([0])
        for px in range(size):
            x = VIEW_X + (px + 0.5) * unit
            y = VIEW_Y + (py + 0.5) * unit
            sdf = rounded_rect_sdf(x, y)
            alpha = max(0.0, min(1.0, 0.5 - sdf / unit))
            if alpha <= 0:
                row += bytes((0, 0, 0, 0))
                continue
            border = max(0.0, min(1.0, 0.5 - (abs(sdf + BORDER_W / 2) - BORDER_W / 2) / unit)) if size >= 48 else 0.0
            d = min(seg_dist(x, y, a, b) for a, b in SEGMENTS)
            line = max(0.0, min(1.0, 0.5 - (d - STROKE_W / 2) / unit))
            base = [BG[c] * (1 - border) + BORDER[c] * border for c in range(3)]
            rgb = [round(base[c] * (1 - line) + accent[c] * line) for c in range(3)]
            row += bytes((*rgb, round(255 * alpha)))
        rows.append(bytes(row))
    raw = b"".join(rows)

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def main(path, color=None):
    accent = GREEN if not color else tuple(int(color.lstrip("#")[i:i + 2], 16) for i in (0, 2, 4))
    sizes = [16, 32, 48, 256]
    images = [render(s, accent) for s in sizes]
    header = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries = b""
    for s, img in zip(sizes, images):
        entries += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(img), offset)
        offset += len(img)
    with open(path, "wb") as f:
        f.write(header + entries + b"".join(images))


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
