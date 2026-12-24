"""Draws the app icon (Assets/Icon/*.png) from shapes. Standard library only."""
import math, pathlib, struct, zlib

N = 512
OUT = pathlib.Path(__file__).resolve().parent.parent / "Assets" / "Icon"


def png(path, pixel):
    rows = bytearray()
    for y in range(N):
        rows.append(0)
        for x in range(N):
            rows.extend(pixel(x + 0.5, y + 0.5))

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", N, N, 8, 6, 0, 0, 0))
                     + chunk(b"IDAT", zlib.compress(bytes(rows), 9)) + chunk(b"IEND", b""))


def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def rounded_box(x, y, cx, cy, hw, hh, r):
    dx, dy = abs(x - cx) - hw + r, abs(y - cy) - hh + r
    return math.hypot(max(dx, 0), max(dy, 0)) + min(max(dx, dy), 0) - r


def triangle(x, y, points):
    inside, best = True, 1e9
    for i in range(3):
        (ax, ay), (bx, by) = points[i], points[(i + 1) % 3]
        ex, ey, px, py = bx - ax, by - ay, x - ax, y - ay
        t = max(0, min(1, (px * ex + py * ey) / (ex * ex + ey * ey)))
        best = min(best, math.hypot(px - ex * t, py - ey * t))
        inside &= ex * py - ey * px >= 0
    return -best if inside else best


def cover(distance):
    return max(0.0, min(1.0, 0.5 - distance))


def background(x, y):
    colour = mix((108, 58, 214), (14, 20, 48), min(1, (x + y) / (2 * N) * 1.15))
    glow = max(0, 1 - math.hypot(x - 256, y - 256) / 250)
    return mix(colour, (70, 120, 255), glow * 0.35)


# XR glasses: two lenses joined by a bridge, with temple arms, inside the central area that adaptive masks never cut.
def foreground(x, y):
    frame, glass = 1e9, 1e9
    for side in (-1, 1):
        cx = 256 + side * 80
        outer = rounded_box(x, y, cx, 262, 70, 54, 36)
        frame = min(frame, max(outer, -rounded_box(x, y, cx, 262, 54, 38, 22)))
        glass = min(glass, rounded_box(x, y, cx, 262, 54, 38, 22))
        # temple arm: slim bar from the outer top corner of the frame
        arm = rounded_box(x, y, 256 + side * 158, 228, 12, 10, 8)
        frame = min(frame, arm)
    frame = min(frame, rounded_box(x, y, 256, 236, 16, 8, 6))      # bridge
    shade = mix((255, 255, 255), (150, 225, 255), max(0, min(1, (y - 200) / 130)))
    f, g = cover(frame), cover(glass)
    shine = cover(abs((x - y * 0.6) % 60 - 30) - 5) * 0.18      # soft diagonal glint
    glass_colour = mix((120, 210, 255), (255, 255, 255), shine / 0.18 * 0.5 if shine else 0)
    alpha = max(f, g * (0.42 + shine))
    colour = mix(glass_colour, shade, f)
    return colour, alpha


def layer(x, y):
    colour, alpha = foreground(x, y)
    return bytes(int(c) for c in colour) + bytes([int(alpha * 255)])


def full(x, y):
    # Legacy and round icons have no mask margin, so the artwork is drawn larger.
    colour, alpha = foreground(256 + (x - 256) / 1.2, 256 + (y - 256) / 1.2)
    out = mix(background(x, y), colour, alpha)
    return bytes(int(c) for c in out) + b"\xff"


OUT.mkdir(parents=True, exist_ok=True)
png(OUT / "background.png", lambda x, y: bytes(int(c) for c in background(x, y)) + b"\xff")
png(OUT / "foreground.png", layer)
png(OUT / "icon.png", full)
