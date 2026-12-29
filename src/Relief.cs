using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Alize
{
    /// <summary>
    /// Fabrique les surfaces en verre et en relief, pixel par pixel, et les garde en mémoire.
    /// La lumière vient d'en haut : ombre dessous, dégradé clair puis sombre, liseré clair en haut et sombre en bas.
    /// </summary>
    internal static class Relief
    {
        public const float ForceVerre = 0.45f, ForcePleine = 0.9f;

        /// <summary>Vrai pendant qu'on étire la fenêtre : le fond et la grande image sont ajustés vite, puis refaits au propre.</summary>
        public static bool EnMouvement;

        private struct Matiere
        {
            public float R, G, B, A;          // couleur de base
            public float Force;               // d'un relief : 0,45 pour du verre, 0,9 pour une surface pleine
            public bool Enfonce;              // la lumière s'inverse
            public float Reflet, HauteurReflet;
            public float BordHaut, BordMilieu, BordBas; // blanc du bord des cartes, de haut en bas
            public float Ombre, FlouOmbre, DecalageOmbre;
            public float TeinteR, TeinteG, TeinteB, TeinteHaut, TeinteBas; // bord coloré d'un élément choisi
        }

        private sealed class Nappe
        {
            public Bitmap Image;
            public int Marge;
        }

        private const int Morceau = 96; // largeur du morceau répété au milieu d'une surface
        private static readonly Dictionary<string, Nappe> Cache = new Dictionary<string, Nappe>();

        public static void Vider()
        {
            foreach (Nappe n in Cache.Values) n.Image.Dispose();
            Cache.Clear();
        }

        // --- ce que l'interface utilise ----------------------------------------

        /// <summary>Verre des boutons : blanc à 9,4 %.</summary>
        public static Color Vitre
        {
            get { return Color.FromArgb(24, 255, 255, 255); }
        }

        /// <summary>Élément qui se clique. Enfoncé, il descend d'un point, perd son ombre, et la lumière s'inverse.</summary>
        public static void Bouton(Graphics g, RectangleF r, float rayon, Color fond, bool pleine, float survol, bool enfonce)
        {
            float haut = r.Height / Echelle.Facteur, h = haut <= 22 ? 2f : haut <= 28.5f ? 2.5f : 3.5f;
            var m = new Matiere
            {
                R = fond.R / 255f, G = fond.G / 255f, B = fond.B / 255f, A = fond.A / 255f,
                Force = pleine ? ForcePleine : ForceVerre, Enfonce = enfonce,
                Ombre = enfonce ? 0 : 0.24f + 0.20f * fond.A / 255f, FlouOmbre = 2.6f * h, DecalageOmbre = h
            };
            if (enfonce) r.Y += Math.Max(1, Echelle.D(1));
            Poser(g, r, rayon, m, "b" + fond.ToArgb() + (pleine ? "p" : "v") + (enfonce ? "e" : ""));
            if (survol > 0.01f) Peindre.Remplir(g, Entier(r), rayon, Color.FromArgb((int)((pleine ? 34 : 19) * survol), 255, 255, 255));
        }

        /// <summary>
        /// Élément choisi : du verre teinté par la couleur vive, avec un bord fin de cette couleur. Jamais de blanc plein, trop fort
        /// sur un fond sombre. Le thème Classique a des cartes colorées : il en faut plus, sinon l'élément paraît en creux.
        /// </summary>
        public static void Choisi(Graphics g, RectangleF r, float rayon, float survol, bool enfonce)
        {
            Teinter(g, r, rayon, Theme.Teinte, 0.58f, 0.34f, 3, survol, enfonce);
        }

        /// <summary>Bouton de l'action principale : le même verre teinté, plus soutenu. En couleur pleine, il écrasait la page.</summary>
        public static void Principal(Graphics g, RectangleF r, float rayon, float survol, bool enfonce)
        {
            Teinter(g, r, rayon, Theme.TeinteForte, 0.62f, 0.44f, 3.5f, survol, enfonce);
        }

        private static void Teinter(Graphics g, RectangleF r, float rayon, Color fond, float force, float ombre, float h, float survol, bool enfonce)
        {
            Color vif = Theme.Vif;
            var m = new Matiere
            {
                R = fond.R / 255f, G = fond.G / 255f, B = fond.B / 255f, A = 1,
                Force = force, Enfonce = enfonce,
                Ombre = enfonce ? 0 : ombre, FlouOmbre = 2.6f * h, DecalageOmbre = h,
                TeinteR = vif.R / 255f, TeinteG = vif.G / 255f, TeinteB = vif.B / 255f, TeinteHaut = 0.76f, TeinteBas = 0.56f
            };
            if (enfonce) r.Y += Math.Max(1, Echelle.D(1));
            Poser(g, r, rayon, m, "s" + fond.ToArgb() + "f" + force + (enfonce ? "e" : ""));
            if (survol > 0.01f) Peindre.Remplir(g, Entier(r), rayon, Theme.Alpha(vif, 0.10f * survol));
        }

        /// <summary>Élément grisé ou imposé : plat, un simple contour.</summary>
        public static void Plat(Graphics g, RectangleF r, float rayon)
        {
            Poser(g, r, rayon, new Matiere { R = 1, G = 1, B = 1, A = 0.06f, BordHaut = 0.10f, BordMilieu = 0.10f, BordBas = 0.10f }, "plat");
        }

        public static void Carte(Graphics g, RectangleF r, float fumee)
        {
            Panneau(g, r, Echelle.D(18), fumee);
        }

        /// <summary>Un voile blanc par-dessus la fumée : devant un Bureau tout noir, la carte se détache quand même.</summary>
        private const float Voile = 14 / 255f;

        /// <summary>
        /// Les cartes et la barre du haut. Transparent : une vitre fumée, un reflet en haut, un bord qui prend la lumière.
        /// Classique : la même carte, simplement un peu plus claire que le fond.
        /// </summary>
        public static void Panneau(Graphics g, RectangleF r, float rayon, float fumee)
        {
            float k = fumee * (1 - Voile), plein = k + Voile;
            var m = new Matiere { R = (13 / 255f * k + Voile) / plein, G = (14 / 255f * k + Voile) / plein, B = (18 / 255f * k + Voile) / plein, A = plein };
            m.FlouOmbre = 20;
            m.DecalageOmbre = 6;
            if (Theme.Transparent)
            {
                m.Reflet = 0.10f;
                m.HauteurReflet = 90;
                m.BordHaut = 0.59f;
                m.BordMilieu = 0.24f;
                m.BordBas = 0.16f;
                m.Ombre = 0.34f;
            }
            else
            {
                m.BordHaut = m.BordMilieu = m.BordBas = 0.125f;
                m.Ombre = 0.30f;
            }

            Poser(g, r, rayon, m, (Theme.Transparent ? "t" : "c") + Math.Round(fumee * 50).ToString("0"));
        }

        /// <summary>Bulles, listes et fenêtres du thème Classique : pleines, on y lit.</summary>
        public static void Dialogue(Graphics g, RectangleF r, float rayon)
        {
            Poser(g, r, rayon, new Matiere
            {
                R = 31 / 255f, G = 33 / 255f, B = 41 / 255f, A = 1,
                Reflet = 0.055f, HauteurReflet = 90, BordHaut = 0.32f, BordMilieu = 0.15f, BordBas = 0.10f,
                Ombre = 0.5f, FlouOmbre = 40, DecalageOmbre = 14
            }, "d");
        }

        /// <summary>
        /// Fenêtre du thème Transparent, posée sur une image déjà floutée de la page : on devine la page sans pouvoir la lire.
        /// </summary>
        public static void Depoli(Graphics g, RectangleF r, float rayon)
        {
            const float f = 0.32f * (1 - Voile), plein = f + Voile;
            Poser(g, r, rayon, new Matiere
            {
                R = (13 / 255f * f + Voile) / plein, G = (14 / 255f * f + Voile) / plein, B = (18 / 255f * f + Voile) / plein, A = plein,
                Reflet = 0.10f, HauteurReflet = 90, BordHaut = 0.59f, BordMilieu = 0.24f, BordBas = 0.16f,
                Ombre = 0.5f, FlouOmbre = 40, DecalageOmbre = 14
            }, "f");
        }

        /// <summary>Petite vitre affichée par-dessus les jeux.</summary>
        public static void Vignette(Graphics g, RectangleF r, float rayon)
        {
            Poser(g, r, rayon, new Matiere
            {
                R = 13 / 255f, G = 14 / 255f, B = 18 / 255f, A = 0.74f,
                Reflet = 0.09f, HauteurReflet = 30, BordHaut = 0.45f, BordMilieu = 0.22f, BordBas = 0.16f,
                Ombre = 0.30f, FlouOmbre = 12, DecalageOmbre = 3
            }, "g");
        }

        // --- fabrication ---------------------------------------------------------

        public static RectangleF Entier(RectangleF r)
        {
            return new RectangleF((float)Math.Round(r.X), (float)Math.Round(r.Y), Math.Max(1, (float)Math.Round(r.Width)), Math.Max(1, (float)Math.Round(r.Height)));
        }

        /// <summary>
        /// Une surface large est toujours la même au milieu : on fabrique les deux bouts et un morceau du milieu,
        /// puis on répète ce morceau. Changer la largeur de la fenêtre ne coûte donc presque rien.
        /// </summary>
        private static void Poser(Graphics g, RectangleF zone, float rayon, Matiere m, string style)
        {
            RectangleF r = Entier(zone);
            int w = (int)r.Width, h = (int)r.Height;
            if (w < 2 || h < 2) return;
            float ray = Math.Min(rayon, Math.Min(w, h) / 2f);
            int bout = (int)Math.Ceiling(ray) + 4 * (int)Math.Ceiling(Echelle.Facteur), fabrique = Math.Min(w, 2 * bout + Morceau);
            string cle = style + "|" + fabrique + "x" + h + "|" + (int)Math.Round(ray * 4) + "|" + (int)Math.Round(Echelle.Facteur * 100);
            Nappe n;
            if (!Cache.TryGetValue(cle, out n))
            {
                if (Cache.Count > 260) Vider();
                Cache[cle] = n = Fabriquer(fabrique, h, ray, m);
            }

            int x = (int)r.X - n.Marge, y = (int)r.Y - n.Marge, H = n.Image.Height;
            if (fabrique == w)
            {
                Copier(g, n.Image, x, y);
                return;
            }

            int cote = n.Marge + bout, fin = x + n.Marge + w - bout;
            InterpolationMode avant = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(n.Image, new Rectangle(x, y, cote, H), 0, 0, cote, H, GraphicsUnit.Pixel);
            for (int i = x + cote; i < fin; i += Morceau)
            {
                int l = Math.Min(Morceau, fin - i);
                g.DrawImage(n.Image, new Rectangle(i, y, l, H), cote, 0, l, H, GraphicsUnit.Pixel);
            }

            g.DrawImage(n.Image, new Rectangle(fin, y, cote, H), n.Image.Width - cote, 0, cote, H, GraphicsUnit.Pixel);
            g.InterpolationMode = avant;
        }

        public static void Copier(Graphics g, Bitmap image, int x, int y)
        {
            InterpolationMode avant = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(image, new Rectangle(x, y, image.Width, image.Height), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
            g.InterpolationMode = avant;
        }

        /// <summary>Distance signée au bord d'un rectangle arrondi : négative dedans, positive dehors.</summary>
        private static float Distance(float x, float y, float dw, float dh, float r)
        {
            float qx = Math.Abs(x) - dw + r, qy = Math.Abs(y) - dh + r;
            float a = qx > 0 ? qx : 0, b = qy > 0 ? qy : 0;
            float dehors = a > 0 && b > 0 ? (float)Math.Sqrt(a * a + b * b) : a + b;
            float dedans = qx > qy ? qx : qy;
            return dehors + (dedans < 0 ? dedans : 0) - r;
        }

        private static float Borner(float v)
        {
            return v < 0 ? 0 : v > 1 ? 1 : v;
        }

        private static Nappe Fabriquer(int w, int h, float rayon, Matiere m)
        {
            float u = Echelle.Facteur, trait = 1.2f * u;
            float flou = m.FlouOmbre * u * 0.5f, dy = m.DecalageOmbre * u;
            int marge = m.Ombre > 0 ? (int)Math.Ceiling(m.FlouOmbre * u * 1.15f + dy) : 1;
            int W = w + 2 * marge, H = h + 2 * marge;
            float dw = w / 2f, dh = h / 2f, ray = Math.Min(rayon, Math.Min(dw, dh));
            float reflet = Math.Max(1, m.HauteurReflet * u);
            var px = new int[W * H];

            for (int j = 0; j < H; j++)
            {
                float y = j + 0.5f - marge - dh, s = Math.Max(-1, Math.Min(1, y / dh)); // -1 en haut, 1 en bas
                float blanc = 0, noir = 0, bordBlanc = 0, bordNoir = 0;
                if (m.Force > 0)
                {
                    if (!m.Enfonce)
                    {
                        if (s < 0) blanc = 0.33f * (float)Math.Pow(-s, 1.6) * m.Force;
                        else noir = 0.36f * (float)Math.Pow(s, 1.4) * m.Force;
                    }
                    else if (s < 0) noir = 0.27f * (float)Math.Pow(-s, 1.4) * m.Force;
                    else blanc = 0.25f * (float)Math.Pow(s, 1.6) * m.Force;

                    float bas = Borner(s / 0.35f);
                    bordBlanc = (0.16f + 0.30f * Math.Max(0, -s)) * (1 - bas) * m.Force;
                    bordNoir = Math.Max(0, 0.23f * s - 0.02f) * bas * m.Force;
                }
                else if (m.BordHaut > 0)
                {
                    bordBlanc = s < 0 ? m.BordMilieu + (m.BordHaut - m.BordMilieu) * -s : m.BordMilieu + (m.BordBas - m.BordMilieu) * s;
                }

                float teinte = m.TeinteHaut > 0 ? m.TeinteHaut + (m.TeinteBas - m.TeinteHaut) * (s + 1) / 2 : 0;
                float lueur = m.Reflet > 0 ? m.Reflet * (float)Math.Pow(Borner(1 - (j + 0.5f - marge) / reflet), 1.6) : 0;
                for (int i = 0; i < W; i++)
                {
                    float x = i + 0.5f - marge - dw;
                    float d = Distance(x, y, dw, dh, ray);
                    float plein = Borner(0.5f - d);
                    float r = 0, g = 0, b = 0, a = 0;

                    if (m.Ombre > 0 && plein < 1)
                    {
                        float o = Distance(x, y - dy, dw, dh, ray) / flou;
                        if (o < 3.4f) a = m.Ombre / (1 + (float)Math.Exp(1.702f * o)) * (1 - plein);
                    }

                    if (plein > 0)
                    {
                        float ca = m.A, cr = m.R * ca, cg = m.G * ca, cb = m.B * ca;
                        float k = blanc + lueur;
                        if (k > 0) { cr += (1 - cr) * k; cg += (1 - cg) * k; cb += (1 - cb) * k; ca += (1 - ca) * k; }
                        if (noir > 0) { cr *= 1 - noir; cg *= 1 - noir; cb *= 1 - noir; ca += (1 - ca) * noir; }
                        if (d > -trait - 1 && teinte > 0)
                        {
                            float c = Borner(plein - Borner(0.5f - d - trait)) * teinte;
                            cr += (m.TeinteR - cr) * c;
                            cg += (m.TeinteG - cg) * c;
                            cb += (m.TeinteB - cb) * c;
                        }
                        else if (d > -trait - 1 && (bordBlanc > 0 || bordNoir > 0))
                        {
                            float c = Borner(plein - Borner(0.5f - d - trait)), cc = c * bordBlanc, cn = c * bordNoir;
                            if (cc > 0) { cr += (1 - cr) * cc; cg += (1 - cg) * cc; cb += (1 - cb) * cc; ca += (1 - ca) * cc; }
                            if (cn > 0) { cr *= 1 - cn; cg *= 1 - cn; cb *= 1 - cn; ca += (1 - ca) * cn; }
                        }

                        r += cr * plein; g += cg * plein; b += cb * plein; a += ca * plein;
                    }

                    if (a <= 0) continue;
                    if (a > 1) a = 1;
                    int ia = (int)(a * 255 + 0.5f);
                    int ir = Math.Min(ia, (int)(r * 255 + 0.5f)), ig = Math.Min(ia, (int)(g * 255 + 0.5f)), ib = Math.Min(ia, (int)(b * 255 + 0.5f));
                    px[j * W + i] = (ia << 24) | (ir << 16) | (ig << 8) | ib;
                }
            }

            return new Nappe { Image = VersImage(px, W, H), Marge = marge };
        }

        public static Bitmap VersImage(int[] px, int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(px, 0, d.Scan0, w * h);
            b.UnlockBits(d);
            return b;
        }

        public static int[] VersPixels(Bitmap b, PixelFormat format)
        {
            var px = new int[b.Width * b.Height];
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, format);
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            b.UnlockBits(d);
            return px;
        }

        /// <summary>Part de la forme couverte par un pixel, pour découper une image aux coins ronds.</summary>
        public static float Couverture(float x, float y, float w, float h, float rayon)
        {
            return Borner(0.5f - Distance(x - w / 2, y - h / 2, w / 2, h / 2, rayon));
        }
    }

    /// <summary>
    /// Ce qu'il y a derrière les cartes. Transparent : rien, on voit le Bureau. Classique : des courants d'air,
    /// très flous et sombres, teintés par la couleur vive.
    /// </summary>
    internal sealed class Fond : IDisposable
    {
        private const int Colonnes = Scene.Colonnes, Rangees = Scene.Rangees;
        private const int Teinte = 20 << 24; // voile noir à 8 % : le verre se devine, et la fenêtre reste cliquable partout
        private static int[] _couches;
        private static int _lc, _hc;
        private readonly float[] _clarte = new float[Colonnes * Rangees];
        private readonly float[] _bureau = Enumerable.Repeat(170f, Colonnes * Rangees).ToArray(); // clair, tant qu'on n'a pas regardé
        private string _cle = "", _style = "";
        private Bitmap _net; // dernière image faite au propre

        public Bitmap Image { get; private set; }

        private static void Charger()
        {
            if (_couches != null) return;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("image.fond.png"))
            using (var b = new Bitmap(s))
            {
                _lc = b.Width;
                _hc = b.Height;
                _couches = Relief.VersPixels(b, PixelFormat.Format32bppArgb);
            }
        }

        /// <summary>Recalcule le fond si la taille, le thème ou la couleur ont changé.</summary>
        public void Preparer(int w, int h)
        {
            w = Math.Max(1, w);
            h = Math.Max(1, h);
            string style = Theme.Transparent + "|" + Theme.Couleur, cle = w + "x" + h + "|" + style + "|" + Relief.EnMouvement;
            if (cle == _cle || (Image != null && Image == _net && style == _style && w == Image.Width && h == Image.Height)) return;
            _cle = cle;
            if (Image != null && Image != _net) Image.Dispose();
            Image = null;
            if (Relief.EnMouvement && !Theme.Transparent && _net != null && style == _style)
            {
                // Une image floue étirée de quelques pixels : la différence ne se voit pas.
                Image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(Image))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(_net, new Rectangle(0, 0, w, h), 0, 0, _net.Width, _net.Height, GraphicsUnit.Pixel);
                }

                return;
            }

            _style = style;
            if (_net != null) _net.Dispose();
            _net = null;
            Fabriquer(w, h);
            _net = Image;
        }

        private void Fabriquer(int w, int h)
        {
            if (Theme.Transparent)
            {
                // Rien d'autre que la vitre : derrière, c'est le Bureau.
                Image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(Image)) g.Clear(Color.FromArgb(Teinte));
                return;
            }

            // Très grande fenêtre : on calcule à moitié taille puis on agrandit. C'est flou, ça ne se voit pas.
            float reduction = (float)Math.Min(1, Math.Sqrt(900000.0 / ((double)w * h)));
            Bitmap petit = Composer(Math.Max(1, (int)(w * reduction)), Math.Max(1, (int)(h * reduction)));
            if (reduction >= 1)
            {
                Image = petit;
                return;
            }

            Image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(Image))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var a = new ImageAttributes())
                {
                    a.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(petit, new Rectangle(-2, -2, w + 4, h + 4), 0, 0, petit.Width, petit.Height, GraphicsUnit.Pixel, a);
                }
            }

            petit.Dispose();
        }

        private Bitmap Composer(int w, int h)
        {
            Charger();
            Color v = Theme.Vif;
            float vr = (float)Math.Pow(v.R / 255.0, 2.2) * 0.42f + 0.004f, vg = (float)Math.Pow(v.G / 255.0, 2.2) * 0.42f + 0.006f, vb = (float)Math.Pow(v.B / 255.0, 2.2) * 0.42f + 0.012f;

            var gamma = new float[2049];
            for (int i = 0; i < gamma.Length; i++) gamma[i] = 255f * 0.52f * (float)Math.Pow(i / 2048.0, 1 / 2.2); // sombre : les cartes sont plus claires que lui

            var x0 = new int[w];
            var fx = new float[w];
            for (int i = 0; i < w; i++)
            {
                float x = (i + 0.5f) * _lc / w - 0.5f;
                x0[i] = Math.Max(0, Math.Min(_lc - 2, (int)Math.Floor(x)));
                fx[i] = Courbes.Borner(x - x0[i], 0, 1);
            }

            Array.Clear(_clarte, 0, _clarte.Length);
            var px = new int[w * h];
            uint grain = 2463534242;
            for (int j = 0; j < h; j++)
            {
                float y = (j + 0.5f) * _hc / h - 0.5f;
                int y0 = Math.Max(0, Math.Min(_hc - 2, (int)Math.Floor(y)));
                float fy = Courbes.Borner(y - y0, 0, 1);
                int haut = y0 * _lc, bas = haut + _lc;
                for (int i = 0; i < w; i++)
                {
                    int a = _couches[haut + x0[i]], b = _couches[haut + x0[i] + 1], c = _couches[bas + x0[i]], d = _couches[bas + x0[i] + 1];
                    float pa = (1 - fx[i]) * (1 - fy), pb = fx[i] * (1 - fy), pc = (1 - fx[i]) * fy, pd = fx[i] * fy;
                    float froid = (((a >> 16) & 255) * pa + ((b >> 16) & 255) * pb + ((c >> 16) & 255) * pc + ((d >> 16) & 255) * pd) / 255f;
                    float vif = (((a >> 8) & 255) * pa + ((b >> 8) & 255) * pb + ((c >> 8) & 255) * pc + ((d >> 8) & 255) * pd) / 255f;
                    float nuit = ((a & 255) * pa + (b & 255) * pb + (c & 255) * pc + (d & 255) * pd) / 255f;
                    froid *= froid;
                    vif *= vif;
                    nuit *= nuit;

                    // Un grain invisible, d'un demi-niveau, évite les marches dans les dégradés sombres.
                    grain ^= grain << 13;
                    grain ^= grain >> 17;
                    grain ^= grain << 5;
                    float bruit = (grain & 1023) / 1023f;
                    int r = (int)(gamma[Indice(0.010f + froid * 0.030f + nuit * 0.020f + vif * vr)] + bruit);
                    int g = (int)(gamma[Indice(0.014f + froid * 0.060f + nuit * 0.016f + vif * vg)] + bruit);
                    int bl = (int)(gamma[Indice(0.030f + froid * 0.120f + nuit * 0.060f + vif * vb)] + bruit);
                    if (r > 255) r = 255;
                    if (g > 255) g = 255;
                    if (bl > 255) bl = 255;
                    px[j * w + i] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | bl;

                    int k = j * Rangees / h * Colonnes + i * Colonnes / w;
                    float l = 0.299f * r + 0.587f * g + 0.114f * bl;
                    if (l > _clarte[k]) _clarte[k] = l;
                }
            }

            return Relief.VersImage(px, w, h);
        }

        private static int Indice(float v)
        {
            int i = (int)(v * 2048);
            return i > 2048 ? 2048 : i;
        }

        /// <summary>
        /// Opacité de la vitre fumée : assez pour que le texte reste lisible (clarté de 72 au plus), pas davantage.
        /// </summary>
        public float Fumee(RectangleF zone, Size taille)
        {
            if (taille.Width < 1 || taille.Height < 1) return 0.6f;
            if (Theme.Transparent) return FumeePour(Clarte(zone, taille), Vitre.Floutee);
            int c0 = (int)(zone.Left * Colonnes / taille.Width), c1 = (int)(zone.Right * Colonnes / taille.Width);
            int l0 = (int)(zone.Top * Rangees / taille.Height), l1 = (int)(zone.Bottom * Rangees / taille.Height);
            float max = 0;
            for (int l = Math.Max(0, l0); l <= Math.Min(Rangees - 1, l1); l++)
                for (int c = Math.Max(0, c0); c <= Math.Min(Colonnes - 1, c1); c++)
                    max = Math.Max(max, _clarte[l * Colonnes + c]);
            float f = max <= 61 ? 0 : (max - 61f) / (max - 14f);
            return (float)Math.Round(Courbes.Borner(f, 0, 0.90f) * 50) / 50f;
        }

        /// <summary>Ce qu'on vient de voir derrière la fenêtre. Les points illisibles gardent leur valeur d'avant.</summary>
        public void Mesurer(float[] clartes)
        {
            for (int i = 0; i < _bureau.Length; i++)
                if (!float.IsNaN(clartes[i])) _bureau[i] = clartes[i];
        }

        /// <summary>Clarté à retenir derrière une zone : presque la plus forte, sans se laisser tromper par une étoile.</summary>
        private float Clarte(RectangleF zone, Size taille)
        {
            var l = new List<float>();
            for (int r = 0; r < Rangees; r++)
                for (int c = 0; c < Colonnes; c++)
                    if (zone.Contains(Scene.PointDeGrille(c, r, Colonnes, Rangees, taille.Width, taille.Height))) l.Add(_bureau[r * Colonnes + c]);
            if (l.Count == 0) return 170;
            l.Sort();
            return l[(int)((l.Count - 1) * 0.92f)];
        }

        /// <summary>
        /// Fumée qu'il faut devant une clarté donnée (0 à 255) pour qu'un texte blanc se lise. Quand le Bureau reste net,
        /// jamais moins de 62 % : un petit texte clair peut passer derrière le nôtre sans qu'on l'ait mesuré.
        /// </summary>
        internal static float FumeePour(float clarte, bool floute)
        {
            float b = clarte * 0.92f; // la teinte de la fenêtre en retire déjà un peu
            return (float)Math.Round(Courbes.Borner((b - 61) / Math.Max(b - 14, 1), floute ? 0.14f : 0.62f, 0.90f) * 50) / 50f;
        }

        public void Dispose()
        {
            if (Image != null && Image != _net) Image.Dispose();
            if (_net != null) _net.Dispose();
            Image = _net = null;
        }
    }

    /// <summary>Le ventilateur de la carte principale, teinté par la couleur vive.</summary>
    internal static class ImageVentilo
    {
        private static Bitmap _teinte;
        private static int _couleur = -1;
        private static Bitmap _affiche;
        private static string _cle = "";

        private static Bitmap Teinter()
        {
            if (_teinte != null && _couleur == Theme.Couleur) return _teinte;
            if (_teinte != null) _teinte.Dispose();
            _couleur = Theme.Couleur;
            Color v = Theme.Vif;
            float[] vif = { (float)Math.Pow(v.R / 255.0, 2.2), (float)Math.Pow(v.G / 255.0, 2.2), (float)Math.Pow(v.B / 255.0, 2.2) };
            float[] neutre = { 0.96f, 0.98f, 1.04f };

            // Exposition douce : rien ne brûle, même l'anneau lumineux.
            var ton = new byte[4097];
            for (int i = 0; i < ton.Length; i++)
            {
                double s = Math.Pow(1 - Math.Exp(-1.9 * i / 1024.0), 1 / 2.2);
                ton[i] = (byte)(255 * Math.Max(0, s - 0.03) / 0.97 + 0.5);
            }

            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("image.ventilo.png"))
            using (var b = new Bitmap(s))
            {
                int[] px = Relief.VersPixels(b, PixelFormat.Format32bppArgb);
                for (int i = 0; i < px.Length; i++)
                {
                    float n = ((px[i] >> 16) & 255) / 255f, c = ((px[i] >> 8) & 255) / 255f;
                    int o = px[i] & 255;
                    n *= n;
                    c *= c * 3;
                    float plus = c > 1.3f ? (c - 1.3f) * 0.10f : 0;
                    int r = ton[Math.Min(4096, (int)((n * neutre[0] + c * vif[0] + plus) * 1024))];
                    int g = ton[Math.Min(4096, (int)((n * neutre[1] + c * vif[1] + plus) * 1024))];
                    int bl = ton[Math.Min(4096, (int)((n * neutre[2] + c * vif[2] + plus) * 1024))];
                    int a = Math.Max(o, Math.Max(r, Math.Max(g, bl)));
                    px[i] = (a << 24) | (r << 16) | (g << 8) | bl;
                }

                _teinte = Relief.VersImage(px, b.Width, b.Height);
            }

            return _teinte;
        }

        // Le ventilateur lui-même, dans l'image. Autour, il n'y a que sa lueur.
        private const float GaucheVentilo = 187, HautVentilo = 96, LargeurVentilo = 630, HauteurVentilo = 678;

        /// <summary>La plus grande place où il tient en entier, calée à droite.</summary>
        public static RectangleF Cadrer(RectangleF place)
        {
            float h = Math.Max(0, Math.Min(place.Height, place.Width * HauteurVentilo / LargeurVentilo)), w = h * LargeurVentilo / HauteurVentilo;
            return Relief.Entier(new RectangleF(place.Right - w, place.Y + (place.Height - h) / 2, w, h));
        }

        public static float LargeurPour(float hauteur)
        {
            return hauteur * LargeurVentilo / HauteurVentilo;
        }

        /// <summary>Dessine le ventilateur en entier dans la zone donnée. Seule sa lueur peut en dépasser, jamais de la carte.</summary>
        public static void Dessiner(Graphics g, RectangleF carte, RectangleF ventilo)
        {
            if (ventilo.Height < 40) return;
            float e = ventilo.Height / HauteurVentilo;
            string cle = (int)ventilo.Height + "|" + Theme.Couleur;
            if (cle != _cle)
            {
                Bitmap source = Teinter();
                if (_affiche != null) _affiche.Dispose();
                _affiche = new Bitmap((int)Math.Ceiling(source.Width * e), (int)Math.Ceiling(source.Height * e), PixelFormat.Format32bppPArgb);
                using (Graphics d = Graphics.FromImage(_affiche))
                {
                    d.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    d.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    d.DrawImage(source, new RectangleF(0, 0, source.Width * e, source.Height * e));
                }

                _cle = cle;
            }

            Region avant = g.Clip;
            RectangleF r = Relief.Entier(carte);
            g.IntersectClip(RectangleF.Inflate(r, -1, -1));
            Relief.Copier(g, _affiche, (int)Math.Round(ventilo.X - GaucheVentilo * e), (int)Math.Round(ventilo.Y - HautVentilo * e));
            g.Clip = avant;
        }
    }
}
