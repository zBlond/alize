# Dessine l'icône d'Alizé : une courbe de température sur un carreau de verre fumé, éclairé d'en haut.
# Le même dessin sert à l'exe, à la barre des tâches et à l'horloge.
# python3 icone.py alize.ico apercu.png
import math, sys, io, struct
import cairocffi as cairo

VIF, IVOIRE = (0x5F, 0xAE, 0xFF), (0xEE, 0xF0, 0xF4)

def rvb(c, k=1.0, vers=None):
    vers = vers or c
    return [(a * k + b * (1 - k)) / 255 for a, b in zip(c, vers)]

def carreau(c, x, y, l, r):
    c.new_sub_path()
    c.arc(x + l - r, y + r, r, -math.pi / 2, 0)
    c.arc(x + l - r, y + l - r, r, 0, math.pi / 2)
    c.arc(x + r, y + l - r, r, math.pi / 2, math.pi)
    c.arc(x + r, y + r, r, math.pi, 1.5 * math.pi)
    c.close_path()

def courbe(c, e, dy=0):
    # Une température qui monte, puis redescend.
    c.new_path()
    c.move_to(5.6 * e, 19.2 * e + dy)
    c.curve_to(9.6 * e, 19.2 * e + dy, 9.3 * e, 8.9 * e + dy, 13.6 * e, 8.9 * e + dy)
    c.curve_to(18.4 * e, 8.9 * e + dy, 17.4 * e, 20.8 * e + dy, 24.6 * e, 20.8 * e + dy)

def dessiner(n):
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, n, n)
    c = cairo.Context(s)
    e = n / 32
    # Le verre fumé, clair en haut et sombre en bas.
    carreau(c, 0, 0, n, n * 0.235)
    g = cairo.LinearGradient(0, 0, 0, n)
    g.add_color_stop_rgb(0, 0x3B / 255, 0x46 / 255, 0x5C / 255)
    g.add_color_stop_rgb(0.5, 0x1F / 255, 0x26 / 255, 0x35 / 255)
    g.add_color_stop_rgb(1, 0x11 / 255, 0x15 / 255, 0x1F / 255)
    c.set_source(g)
    c.fill()
    # Le bord attrape la lumière, surtout en haut.
    t = max(1, round(e * 0.5))
    carreau(c, t / 2, t / 2, n - t, n * 0.235 - t / 2)
    g = cairo.LinearGradient(0, 0, 0, n)
    g.add_color_stop_rgba(0, 1, 1, 1, 0.42)
    g.add_color_stop_rgba(0.35, 1, 1, 1, 0.16)
    g.add_color_stop_rgba(1, 1, 1, 1, 0.09)
    c.set_source(g)
    c.set_line_width(t)
    c.stroke()

    # Sous la courbe, un voile de la même couleur.
    c.save()
    carreau(c, t, t, n - 2 * t, n * 0.235 - t)
    c.clip()
    courbe(c, e)
    c.line_to(24.6 * e, n)
    c.line_to(5.6 * e, n)
    c.close_path()
    g = cairo.LinearGradient(0, 8 * e, 0, 28 * e)
    g.add_color_stop_rgba(0, *rvb(VIF), 0.62)
    g.add_color_stop_rgba(1, *rvb(VIF), 0.0)
    c.set_source(g)
    c.fill()
    c.restore()

    trait = max(2.0, (3.7 if n <= 24 else 3.2) * e)
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.set_line_join(cairo.LINE_JOIN_ROUND)
    point = (4.6 if n <= 24 else 4.1) * e
    if n >= 32:  # une ombre dessous, invisible en plus petit
        for k in range(4):
            c.set_source_rgba(0, 0, 0, 0.12)
            courbe(c, e, (0.6 + 0.4 * k) * e)
            c.set_line_width(trait + 0.3 * k * e)
            c.stroke()
            c.arc(24.6 * e, (21.6 + 0.4 * k) * e, point + 0.15 * k * e, 0, 2 * math.pi)
            c.fill()
    courbe(c, e)
    c.set_line_width(trait)
    g = cairo.LinearGradient(0, 7 * e, 0, 23 * e)
    g.add_color_stop_rgb(0, *rvb(VIF, 0.66, (255, 255, 255)))
    g.add_color_stop_rgb(0.5, *rvb(VIF))
    g.add_color_stop_rgb(1, *rvb(VIF, 0.92, (0, 0, 0)))
    c.set_source(g)
    c.stroke()
    c.arc(24.6 * e, 20.8 * e, point, 0, 2 * math.pi)
    g = cairo.LinearGradient(0, 20.8 * e - point, 0, 20.8 * e + point)
    g.add_color_stop_rgb(0, 1, 1, 1)
    g.add_color_stop_rgb(0.5, *rvb(IVOIRE))
    g.add_color_stop_rgb(1, 0xB9 / 255, 0xBB / 255, 0xBF / 255)
    c.set_source(g)
    c.fill()
    f = io.BytesIO()
    s.write_to_png(f)
    return f.getvalue()

tailles = [16, 20, 24, 32, 40, 48, 64, 128, 256]
images = [dessiner(n) for n in tailles]

def bmp(n):
    # Les petites tailles en BMP : le compilateur et les vieux menus de Windows les lisent mieux que le PNG.
    from PIL import Image
    im = Image.open(io.BytesIO(images[tailles.index(n)])).convert("RGBA").transpose(Image.FLIP_TOP_BOTTOM)
    r, v, b, a = im.split()
    corps = Image.merge("RGBA", (b, v, r, a)).tobytes()
    masque = b"\0" * (((n + 31) // 32 * 4) * n)
    return struct.pack("<IiiHHIIiiII", 40, n, 2 * n, 1, 32, 0, len(corps) + len(masque), 0, 0, 0, 0) + corps + masque

donnees = [images[i] if n >= 256 else bmp(n) for i, n in enumerate(tailles)]
with open(sys.argv[1], "wb") as f:
    f.write(struct.pack("<HHH", 0, 1, len(tailles)))
    ou = 6 + 16 * len(tailles)
    for n, d in zip(tailles, donnees):
        f.write(struct.pack("<BBBBHHII", n % 256, n % 256, 0, 0, 1, 32, len(d), ou))
        ou += len(d)
    for d in donnees: f.write(d)
open(sys.argv[2], "wb").write(images[-1])
