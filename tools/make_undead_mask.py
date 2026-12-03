# Usage: python tools/make_undead_mask.py assets/levels/Undead/PNG/undead_ground.png assets/levels/Undead/PNG/undead_wall_mask.png preview.png
# needs numpy, pillow, scipy. Re-run it if the undead ground art changes.
# builds the walkable/blocked mask for the undead map from its ground art
import sys
import numpy as np
from PIL import Image
from scipy import ndimage

src, out, preview = sys.argv[1], sys.argv[2], sys.argv[3]
im = np.array(Image.open(src).convert('RGB')).astype(int)
r, g, b = im[..., 0], im[..., 1], im[..., 2]
lum = (r + g + b) / 3
water = (b - r > 22) & (b > g + 4)
floor = (lum > 44) & ~water
# fill grout lines / small dark details inside the floor
floor = ndimage.binary_closing(floor, structure=np.ones((9, 9)), iterations=1)
holes = ndimage.binary_fill_holes(floor) & ~floor
hl, hn = ndimage.label(holes)
hs = ndimage.sum(holes, hl, range(1, hn + 1))
small_holes = np.isin(hl, [i + 1 for i, s in enumerate(hs) if s < 2500])
floor = (floor | small_holes) & ~ndimage.binary_dilation(water, iterations=3)
floor = ndimage.binary_opening(floor, structure=np.ones((5, 5)))
# drop tiny floor islands
lab, n = ndimage.label(floor)
sizes = ndimage.sum(floor, lab, range(1, n + 1))
keep = np.isin(lab, [i + 1 for i, s in enumerate(sizes) if s > 4000])
blocked = ~keep
# quarter size like grassland_pit_mask.png (MaskScale = 4)
h, w = blocked.shape
small = blocked[: h // 4 * 4, : w // 4 * 4].reshape(h // 4, 4, w // 4, 4).mean(axis=(1, 3)) > 0.5
alpha = (small * 255).astype(np.uint8)
mask = np.zeros((h // 4, w // 4, 4), np.uint8)
mask[..., 3] = alpha
Image.fromarray(mask, 'RGBA').save(out)
# preview: red = blocked
pv = Image.open(src).convert('RGB').resize((w // 2, h // 2))
ov = np.array(pv).astype(float)
big = np.kron(small, np.ones((2, 2))).astype(bool)
big = big[: ov.shape[0], : ov.shape[1]]
ov[: big.shape[0], : big.shape[1]][big] = ov[: big.shape[0], : big.shape[1]][big] * 0.4 + np.array([200, 30, 30]) * 0.6
Image.fromarray(ov.astype(np.uint8)).save(preview)
print('mask', mask.shape, 'blocked %.2f' % small.mean())
