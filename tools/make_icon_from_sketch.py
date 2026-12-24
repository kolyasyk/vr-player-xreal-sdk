"""Builds Assets/Icon/*.png from tools/glasses_sketch.png: the glasses only (no sketch frame), keyed off the paper."""
import pathlib
import numpy as np
from PIL import Image, ImageFilter

root = pathlib.Path(__file__).resolve().parent
out = root.parent / "Assets" / "Icon"
N = 512
PAPER = (246, 244, 240)

src = Image.open(root / "glasses_sketch.png").convert("RGB")
box = (66, 112, 508, 462)            # tight around the glasses, excludes the frame and guide lines
crop = np.asarray(src.crop(box)).astype(float)
h, w = crop.shape[:2]
# alpha: how far each pixel is from the paper colour, soft-keyed
dist = np.sqrt(((crop - np.array(PAPER)) ** 2).sum(axis=2))
alpha = np.clip((dist - 70) / 60, 0, 1)
# feather the crop edge so the cut is invisible
yy, xx = np.mgrid[0:h, 0:w]
edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy))
alpha *= np.clip(edge / 12, 0, 1)
rgba = np.dstack([crop, alpha * 255]).astype(np.uint8)
art = Image.fromarray(rgba, "RGBA")


def place(width):
    scale = width / w
    img = art.resize((width, round(h * scale)), Image.LANCZOS)
    layer = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    layer.alpha_composite(img, ((N - img.width) // 2, (N - img.height) // 2))
    return layer


bg = Image.new("RGBA", (N, N), PAPER + (255,))
# adaptive icon: art inside the 66% safe zone
place(330).save(out / "foreground.png")
bg.save(out / "background.png")
# legacy / round icon: full-bleed square, art a bit larger
full = bg.copy()
full.alpha_composite(place(400))
full.save(out / "icon.png")
