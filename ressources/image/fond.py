# Fond vivant d'Alizé : des courants d'air lumineux, très flous. Trois couches recolorées par l'appli :
#   R : lumière froide de base   G : couleur vive   B : profondeur (indigo)
import sys, numpy as np
from PIL import Image
rng = np.random.default_rng(11)
L, H = 640, 420
def flou(x, r):
    k = int(r * 3) * 2 + 1
    t = np.arange(k) - k // 2; g = np.exp(-t * t / (2 * r * r)); g /= g.sum()
    y = np.apply_along_axis(lambda v: np.convolve(np.pad(v, k // 2, 'edge'), g, 'valid'), 0, x)
    return np.apply_along_axis(lambda v: np.convolve(np.pad(v, k // 2, 'edge'), g, 'valid'), 1, y)
def bruit(n, m):
    g = rng.random((m, n)); im = Image.fromarray(g.astype('float32'), mode='F').resize((L, H), Image.BICUBIC)
    return np.asarray(im)
x, y = np.meshgrid(np.linspace(0, 1, L), np.linspace(0, 1, H))
wx = bruit(5, 4) * .6 + bruit(9, 7) * .25; wy = bruit(5, 4) * .6 + bruit(9, 7) * .25
def ruban(cy, pente, amp, freq, phase, ep, w=1.0):
    c = cy + pente * (x - .5) + amp * np.sin(2 * np.pi * (freq * x + phase) + 2.2 * (wx - .42))
    d = (y + .20 * (wy - .42) - c) / ep
    return w * np.exp(-d * d)
vif = ruban(.34, -.30, .10, .80, .05, .105, 1.0) + ruban(.72, -.22, .08, 1.0, .45, .085, .62) + ruban(.08, .12, .05, .7, .2, .09, .35)
froid = ruban(.50, -.34, .11, .75, .20, .13, .75) + ruban(.95, -.10, .06, .9, .7, .13, .55)
prof = .55 + .45 * np.cos(np.pi * (.7 * x + .45 * y - .15)) + .35 * bruit(4, 3)
vif *= .55 + .75 * bruit(6, 4); froid *= .5 + .8 * bruit(5, 4)
vif, froid, prof = flou(vif, 15), flou(froid, 17), flou(prof, 24)
def coder(a): a = a - a.min(); a = a / a.max(); return (np.sqrt(a) * 255 + .5).astype('uint8')
Image.fromarray(np.dstack([coder(froid), coder(vif), coder(prof)])).save(sys.argv[1], optimize=True)
