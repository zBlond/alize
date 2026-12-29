using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Alize
{
    /// <summary>
    /// Zoom de l'interface : celui de Windows, multiplié par celui de la fenêtre. La même règle que Plein Régime, pour que
    /// deux fenêtres de même taille montrent les mêmes textes et les mêmes boutons.
    /// </summary>
    internal static class Echelle
    {
        public const int Largeur = 1180, Hauteur = 800; // la fenêtre où tout est à 100 %, sa taille de départ
        public static float Ecran = 1f;
        public static float Fenetre = 1f;
        public static float Taille = 1f; // choisie dans les réglages, de 90 à 120 %

        public static float Facteur
        {
            get { return Ecran * Fenetre; }
        }

        public static void Preparer(string[] args)
        {
            int i = Array.IndexOf(args, "--echelle");
            float f;
            if (i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out f))
            {
                Ecran = f;
                return;
            }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Ecran = Math.Max(1f, g.DpiX / 96f);
        }

        /// <summary>
        /// Une fenêtre plus grande agrandit tout, dans les deux sens ; une fenêtre basse ne réduit rien, la page défile.
        /// Renvoie vrai si le zoom change. On avance par pas de 2 % pour ne pas tout redessiner à chaque pixel.
        /// </summary>
        public static bool Adapter(int largeur, int hauteur)
        {
            float x = largeur / Ecran, y = hauteur / Ecran;
            float z = Math.Min(1.6f, Math.Max(0.85f, Math.Min(x / Largeur, Math.Max(1f, y / Hauteur)))) * Taille;
            // Toute la largeur doit rester visible. Sous 1000 points, les pages passent en une colonne et demandent moins de place.
            z = Math.Max(0.76f, Math.Min(z, x / (x >= 1000 ? 1000f : 640f)));
            z = (float)Math.Floor(z * 50 + 0.01f) / 50f;
            if (Math.Abs(z - Fenetre) < 0.001f) return false;
            Fenetre = z;
            Police.Vider();
            Relief.Vider();
            return true;
        }

        /// <summary>Dessine à la taille de Windows, sans le zoom de la fenêtre. Sert à l'affichage en jeu.</summary>
        public static void SansZoom(Action dessin)
        {
            float avant = Fenetre;
            Fenetre = 1f;
            try { dessin(); }
            finally { Fenetre = avant; }
        }

        public static int D(float v)
        {
            return (int)Math.Round(v * Facteur);
        }
    }

    internal static class Theme
    {
        public static readonly string[] NomsCouleurs = { "Rouge", "Orange", "Vert", "Bleu", "Violet" };
        private static readonly int[] Vives = { 0xFF5C5C, 0xFF9A4D, 0x4FD19A, 0x5FAEFF, 0xB095FF };

        public static readonly Color Texte = Hex(0xF5F6F8);
        public static readonly Color Encre = Hex(0x12151A);
        public static readonly Color Ivoire = Hex(0xEEF0F4);
        public static readonly Color Alerte = Hex(0xFF8A7A);
        public static readonly Color Secondaire = Color.FromArgb(191, 255, 255, 255); // blanc à 75 %
        public static readonly Color SurBouton = Color.FromArgb(235, 255, 255, 255);  // blanc à 92 %
        public static readonly Color Gris = Color.FromArgb(150, 255, 255, 255);       // le reste, dans les graphiques
        public static readonly Color Eteint = Color.FromArgb(120, 255, 255, 255);     // texte d'un réglage grisé
        public static readonly Color Trait = Color.FromArgb(28, 255, 255, 255);

        public static bool Portable; // un portable est fait pour tourner plus chaud
        public static bool Verre = true; // le thème choisi. Transparent dit si ça marche sur ce PC
        public static bool Floute;
        public static int Couleur = 3;

        /// <summary>Vrai quand on voit le Bureau à travers la fenêtre. Sinon, c'est le thème Classique.</summary>
        public static bool Transparent { get { return Verre && Vitre.Active; } }

        public static Color Vif { get { return CouleurVive(Couleur); } }

        /// <summary>Fond d'un élément choisi.</summary>
        public static Color Teinte { get { return Doser(Transparent ? 0.32f : 0.50f); } }

        /// <summary>Fond du bouton principal : la même matière, plus soutenue.</summary>
        public static Color TeinteForte { get { return Doser(0.62f); } }

        /// <summary>La couleur vive sur un gris foncé, dosée pour que le texte blanc se lise toujours bien.</summary>
        private static Color Doser(float dose)
        {
            Color v = Vif;
            while (true)
            {
                Color c = Color.FromArgb((int)Math.Round(29 + (v.R - 29) * dose), (int)Math.Round(30 + (v.G - 30) * dose), (int)Math.Round(34 + (v.B - 34) * dose));
                if (dose < 0.12f || Contraste(Texte, c) >= 5) return c;
                dose -= 0.01f;
            }
        }

        internal static double Contraste(Color a, Color b)
        {
            double x = Clarte(a), y = Clarte(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Clarte(Color c)
        {
            return 0.2126 * Lineaire(c.R) + 0.7152 * Lineaire(c.G) + 0.0722 * Lineaire(c.B);
        }

        private static double Lineaire(byte v)
        {
            double x = v / 255.0;
            return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }

        public static Color CouleurVive(int i)
        {
            return Hex(Vives[i < 0 || i >= Vives.Length ? 3 : i]);
        }

        public static void Appliquer(Reglages r)
        {
            Verre = r.Theme != "classique";
            Floute = r.FondFloute;
            Echelle.Taille = r.Taille / 100f;
            Sons.Actifs = r.Sons;
            Couleur = r.Couleur;
            Portable = r.Portable;
            Relief.Vider();
        }

        public static Color Hex(int rvb)
        {
            return Color.FromArgb(255, (rvb >> 16) & 255, (rvb >> 8) & 255, rvb & 255);
        }

        public static Color Alpha(Color c, float a)
        {
            return Color.FromArgb((int)Math.Round(Courbes.Borner(a, 0, 1) * 255), c.R, c.G, c.B);
        }

        /// <summary>Repères de température : normal, chaud, trop chaud.</summary>
        private static float[] Reperes(Famille f)
        {
            if (Portable)
                switch (f)
                {
                    case Famille.Processeur: return new[] { 68f, 88f, 98f };
                    case Famille.CarteGraphique: return new[] { 68f, 82f, 90f };
                    case Famille.CarteMere: return new[] { 55f, 72f, 85f };
                    default: return new[] { 50f, 62f, 72f };
                }

            switch (f)
            {
                case Famille.Processeur: return new[] { 60f, 78f, 90f };
                case Famille.CarteGraphique: return new[] { 62f, 78f, 87f };
                case Famille.CarteMere: return new[] { 48f, 65f, 80f };
                default: return new[] { 45f, 58f, 68f };
            }
        }

        /// <summary>0 : frais, 1 : normal, 2 : chaud, 3 : trop chaud.</summary>
        public static int Niveau(float? t, Famille f)
        {
            if (!t.HasValue) return 0;
            float[] r = Reperes(f);
            return t >= r[2] ? 3 : t >= r[1] ? 2 : t >= r[0] ? 1 : 0;
        }

        /// <summary>Les nombres restent blancs. Ils ne changent de couleur que s'il y a un problème.</summary>
        public static Color PourTemperature(float? t, Famille f)
        {
            return Niveau(t, f) == 3 ? Alerte : Texte;
        }
    }

    /// <summary>Police Onest, rangée dans l'exe. Six tailles et pas une de plus : 13, 15, 17, 20, 26, 36.</summary>
    internal static class Police
    {
        // Une collection par graisse : dans une seule, Windows n'en retrouvait qu'une et les titres passaient en Segoe UI.
        private static readonly List<PrivateFontCollection> Collections = new List<PrivateFontCollection>();
        private static readonly Dictionary<int, FontFamily> Familles = new Dictionary<int, FontFamily>();
        private static readonly Dictionary<int, Font> Cache = new Dictionary<int, Font>();
        private static readonly List<IntPtr> Memoire = new List<IntPtr>(); // doit rester en vie autant que les polices

        static Police()
        {
            foreach (KeyValuePair<int, string[]> p in new Dictionary<int, string[]>
            {
                { 400, new[] { "Onest", "Onest" } }, { 500, new[] { "OnestMedium", "OnestMoyenne" } },
                { 600, new[] { "OnestSemiBold", "OnestForte" } }, { 700, new[] { "OnestBold", "OnestGrasse" } }
            })
            {
                // Pour les essais sous Linux : la police est installée dans le système.
                FontFamily f = Systeme.Windows ? Charger(p.Value[0]) : FontFamily.Families.FirstOrDefault(x => x.Name == p.Value[1]);
                if (f != null) Familles[p.Key] = f;
            }
        }

        /// <summary>« 4 sur 4 » quand toutes les graisses sont là. Pour le diagnostic.</summary>
        public static string Etat { get { return Familles.Count + " sur 4"; } }

        private static FontFamily Charger(string nom)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("police." + nom + ".ttf"))
                {
                    var octets = new byte[s.Length];
                    int lu = 0;
                    while (lu < octets.Length)
                    {
                        int n = s.Read(octets, lu, octets.Length - lu);
                        if (n <= 0) break;
                        lu += n;
                    }

                    IntPtr p = Marshal.AllocCoTaskMem(octets.Length);
                    Marshal.Copy(octets, 0, p, octets.Length);
                    Memoire.Add(p);
                    var c = new PrivateFontCollection();
                    c.AddMemoryFont(p, octets.Length);
                    Collections.Add(c);

                    // Pour que les champs de texte de Windows la trouvent aussi.
                    uint nombre;
                    AddFontMemResourceEx(p, (uint)octets.Length, IntPtr.Zero, out nombre);
                    if (c.Families.Length > 0) return c.Families[0];
                }

                Journal.Ecrire("Police " + nom + " illisible");
            }
            catch (Exception e)
            {
                Journal.Ecrire("Police " + nom + " non chargée", e);
            }

            return null;
        }

        private static Font Creer(int graisse, float pixels)
        {
            FontFamily f;
            if (Familles.TryGetValue(graisse, out f))
                foreach (FontStyle s in new[] { FontStyle.Regular, FontStyle.Bold })
                    if (f.IsStyleAvailable(s)) return new Font(f, pixels, s, GraphicsUnit.Pixel);
            FontStyle style = graisse >= 600 ? FontStyle.Bold : FontStyle.Regular;
            if (Familles.TryGetValue(400, out f) && f.IsStyleAvailable(style)) return new Font(f, pixels, style, GraphicsUnit.Pixel);
            return new Font("Segoe UI", pixels, style, GraphicsUnit.Pixel);
        }

        public static Font De(int taille, int graisse)
        {
            float pixels = Math.Max(1, taille * Echelle.Facteur);
            int cle = (int)Math.Round(pixels * 20) * 1000 + graisse;
            Font f;
            if (Cache.TryGetValue(cle, out f)) return f;
            Cache[cle] = f = Creer(graisse, pixels);
            return f;
        }

        public static void Vider()
        {
            foreach (Font f in Cache.Values) f.Dispose();
            foreach (Font f in Secours.Values) f.Dispose();
            Cache.Clear();
            Secours.Clear();
        }

        private static readonly Dictionary<int, Font> Secours = new Dictionary<int, Font>();

        /// <summary>
        /// Onest ne contient que les lettres latines. Un nom de jeu en japonais, par exemple, passe en Segoe UI,
        /// que Windows sait compléter avec ses autres polices.
        /// </summary>
        public static Font Pour(string texte, Font f)
        {
            bool couvert = true;
            foreach (char c in texte)
                if (!(c == '\n' || (c >= ' ' && c <= '~') || (c >= 0xA0 && c <= 0xFF) || c == 0x152 || c == 0x153 || (c >= 0x2018 && c <= 0x201E) || c == 0x2013 || c == 0x2014 || c == 0x2026 || c == 0x20AC || c == 0x2122))
                {
                    couvert = false;
                    break;
                }

            if (couvert) return f;
            bool gras = f.Bold || f.Name.EndsWith("Forte", StringComparison.Ordinal) || f.Name.EndsWith("Grasse", StringComparison.Ordinal);
            int cle = (int)Math.Round(f.Size * 20) * 2 + (gras ? 1 : 0);
            Font s;
            if (!Secours.TryGetValue(cle, out s)) Secours[cle] = s = new Font("Segoe UI", f.Size, gras ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return s;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr AddFontMemResourceEx(IntPtr police, uint taille, IntPtr reserve, out uint nombre);
    }

    /// <summary>Petits outils de dessin partagés.</summary>
    internal static class Peindre
    {
        private static readonly StringFormat UneLigne = Format(true);
        private static readonly StringFormat Lignes = Format(false);

        private static StringFormat Format(bool uneLigne)
        {
            var f = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter };
            f.FormatFlags = uneLigne ? StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces : StringFormatFlags.MeasureTrailingSpaces;
            return f;
        }

        public static void Qualite(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // Onest n'a pas d'instructions pour se caler sur les pixels : sans calage, l'espace entre les lettres reste régulier.
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
        }

        public static void Texte(Graphics g, string texte, Font f, Color c, RectangleF r,
            StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center, bool lignes = false)
        {
            if (string.IsNullOrEmpty(texte) || r.Width <= 1 || r.Height <= 1) return;
            f = Police.Pour(texte, f);
            StringFormat s = lignes ? Lignes : UneLigne;
            s.Alignment = h;
            s.LineAlignment = v;
            using (var b = new SolidBrush(c)) g.DrawString(texte, f, b, r, s);
        }

        public static float Largeur(Graphics g, string texte, Font f)
        {
            if (string.IsNullOrEmpty(texte)) return 0;
            f = Police.Pour(texte, f);
            UneLigne.Alignment = StringAlignment.Near;
            return g.MeasureString(texte, f, new SizeF(10000, 1000), UneLigne).Width;
        }

        public static float Hauteur(Graphics g, string texte, Font f, float largeur)
        {
            if (string.IsNullOrEmpty(texte)) return 0;
            f = Police.Pour(texte, f);
            Lignes.Alignment = StringAlignment.Near;
            return g.MeasureString(texte, f, new SizeF(largeur, 10000), Lignes).Height;
        }

        public static GraphicsPath Arrondi(RectangleF r, float rayon)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rayon * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }

            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Remplir(Graphics g, RectangleF r, float rayon, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0 || c.A == 0) return;
            using (GraphicsPath p = Arrondi(r, rayon))
            using (var b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        public static void Contour(Graphics g, RectangleF r, float rayon, Color c, float epaisseur)
        {
            using (GraphicsPath p = Arrondi(r, rayon))
            using (var s = new Pen(c, epaisseur))
                g.DrawPath(s, p);
        }

        /// <summary>Petite flèche des boutons qui ouvrent une liste.</summary>
        public static void Chevron(Graphics g, float x, float y, Color c)
        {
            float u = Echelle.Facteur;
            using (var s = new Pen(c, 1.7f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(s, new[] { new PointF(x - 3.6f * u, y - 1.8f * u), new PointF(x, y + 1.8f * u), new PointF(x + 3.6f * u, y - 1.8f * u) });
        }
    }
}
