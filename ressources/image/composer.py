# Transforme le rendu brut en deux petites images que l'appli recolore : ventilo.png (R neutre, G vif, B opacité)
import sys, numpy as np
from PIL import Image
L, H = int(sys.argv[2]), int(sys.argv[3])
a = np.fromfile(sys.argv[1], np.float32).reshape(H, L, 3)
neutre, vif, op = a[..., 0], a[..., 1], np.clip(a[..., 2], 0, 1)
def flou(x, r):
    k = int(r * 4) * 2 + 1
    t = np.arange(k) - k // 2; g = np.exp(-t * t / (2 * r * r)); g /= g.sum()
    y = np.apply_along_axis(lambda v: np.convolve(v, g, 'same'), 0, x)
    return np.apply_along_axis(lambda v: np.convolve(v, g, 'same'), 1, y)
fort = np.maximum(vif - 1.0, 0)
halo = flou(fort, H * .012) * .55 + flou(fort, H * .040) * .60
vif = vif + halo
def coder(x, m): return (np.sqrt(np.clip(x / m, 0, 1)) * 255 + .5).astype('uint8')
Image.fromarray(np.dstack([coder(neutre, 1.0), coder(vif, 3.0), (op * 255 + .5).astype('uint8')])).save(sys.argv[4], optimize=True)
