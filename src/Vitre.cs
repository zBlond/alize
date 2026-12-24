using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Alize
{
    /// <summary>
    /// Rend la fenêtre transparente là où son dessin l'est : on voit le Bureau entre les cartes.
    /// Windows répond toujours oui, même quand rien ne change à l'écran. On vérifie donc une fois avec une mire,
    /// et on passe au thème Classique si elle ne se voit pas.
    /// À ne pas remettre : le voile transparent (état 2) et le cadre étendu. Ils remplissent la fenêtre avec la couleur
    /// d'accentuation de Windows (vu sur Windows 11, version 26300).
    /// </summary>
    internal static class Vitre
    {
        /// <summary>Vrai quand la fenêtre laisse voir ce qu'il y a derrière elle.</summary>
        public static bool Active;

        /// <summary>Vrai quand Windows floute ce qu'il y a derrière.</summary>
        public static bool Floutee;

        public static string Etat = "pas encore vérifiée"; // pour le diagnostic

        /// <summary>Hors de Windows, les essais posent une fausse image de Bureau derrière la fenêtre.</summary>
        public static Bitmap FauxBureau;

        /// <summary>Rien n'est définitif, et seule notre fenêtre est concernée.</summary>
        public static void Poser(IntPtr h, bool transparente, bool flou)
        {
            Floutee = transparente && flou;
            if (!Systeme.Windows) return;
            try
            {
                // Une zone de flou vide : Windows tient alors compte de l'opacité de chaque point.
                IntPtr vide = CreateRectRgn(0, 0, -1, -1);
                var b = new Zones { Options = 1 | 2, Actif = transparente ? 1 : 0, Zone = vide };
                DwmEnableBlurBehindWindow(h, ref b);
                DeleteObject(vide);

                // Le fond que Windows 11 dessine de lui-même gênerait : 0, comme il veut ; 1, aucun.
                int fond = transparente ? 1 : 0;
                DwmSetWindowAttribute(h, 38, ref fond, 4);

                Teinter(h, Floutee ? 3 : 0);
                SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x2 | 0x1 | 0x4 | 0x10 | 0x20); // relire le cadre, sans rien bouger
            }
            catch (Exception e)
            {
                Journal.Ecrire("Transparence", e);
            }
        }

        /// <summary>
        /// Windows peut-il flouter en ce moment ? Pas quand ses effets de transparence sont coupés, ni en économie de batterie.
        /// </summary>
        public static bool PeutFlouter
        {
            get
            {
                if (!Systeme.Windows) return true;
                try
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                        if (k != null && Convert.ToInt32(k.GetValue("EnableTransparency", 1)) == 0) return false;
                    Alimentation a;
                    return !GetSystemPowerStatus(out a) || a.Economie != 1;
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Effets de transparence", e);
                    return false;
                }
            }
        }

        /// <summary>État 0 : rien. 3 : flou, sans teinte. Une option non nulle rendrait tout opaque.</summary>
        public static void Teinter(IntPtr h, int etat)
        {
            IntPtr p = Marshal.AllocHGlobal(16);
            try
            {
                // État, options, teinte, animation.
                Marshal.Copy(new[] { etat, 0, 0, 0 }, 0, p, 4);
                var d = new Composition { Attribut = 19, Donnees = p, Taille = new IntPtr(16) };
                SetWindowCompositionAttribute(h, ref d);
            }
            catch (EntryPointNotFoundException)
            {
                // Vieux Windows : cette façon n'existe pas.
            }
            finally
            {
                Marshal.FreeHGlobal(p);
            }
        }

        /// <summary>Couleur affichée en un point de l'écran, ou null si elle est illisible.</summary>
        public static Color? Lire(Point p)
        {
            IntPtr ecran = GetDC(IntPtr.Zero);
            try
            {
                int c = GetPixel(ecran, p.X, p.Y);
                if (c == -1) return null;
                return Color.FromArgb(c & 255, (c >> 8) & 255, (c >> 16) & 255);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, ecran);
            }
        }

        /// <summary>Vrai si on se sert de notre fenêtre, et si ce point de l'écran la montre bien.</summary>
        public static bool EstDevant(IntPtr fenetre, Point p)
        {
            return GetForegroundWindow() == fenetre && GetAncestor(WindowFromPoint(p), 2) == fenetre;
        }

        public static void GlisserDessous(IntPtr h, IntPtr fenetre, Rectangle r)
        {
            const uint options = 0x10 | 0x200 | 0x400; // sans l'activer, ni déranger l'ordre des autres fenêtres
            SetWindowPos(h, fenetre, r.X, r.Y, r.Width, r.Height, options | 0x40);
            SetWindowPos(fenetre, IntPtr.Zero, 0, 0, 0, 0, options | 0x1 | 0x2); // la nôtre reste devant
        }

        /// <summary>
        /// Clarté de ce qu'il y a derrière la fenêtre, en une grille de points. On connaît notre dessin et son opacité :
        /// on les retire de ce qui est affiché, et il reste le Bureau. Rien n'est gardé, seule la clarté sert.
        /// </summary>
        public static float[] Regarder(Point origine, int[] dessin, int colonnes, int rangees, int w, int h)
        {
            var clartes = new float[colonnes * rangees];
            for (int i = 0; i < clartes.Length; i++) clartes[i] = float.NaN;
            Rectangle visible = Rectangle.Intersect(new Rectangle(origine.X, origine.Y, w, h), SystemInformation.VirtualScreen);
            if (visible.Width < 1 || visible.Height < 1) return clartes;

            IntPtr ecran = GetDC(IntPtr.Zero), memoire = CreateCompatibleDC(ecran), bits, image = IntPtr.Zero, avant = IntPtr.Zero;
            try
            {
                image = Toile.CreerImage(ecran, visible.Width, visible.Height, out bits);
                if (image == IntPtr.Zero) return clartes;
                avant = SelectObject(memoire, image);
                if (!BitBlt(memoire, 0, 0, visible.Width, visible.Height, ecran, visible.X, visible.Y, 0x00CC0020)) return clartes;
                GdiFlush();
                for (int r = 0; r < rangees; r++)
                    for (int c = 0; c < colonnes; c++)
                    {
                        Point p = Scene.PointDeGrille(c, r, colonnes, rangees, w, h);
                        int x = p.X + origine.X - visible.X, y = p.Y + origine.Y - visible.Y;
                        if (x < 0 || y < 0 || x >= visible.Width || y >= visible.Height) continue;
                        clartes[r * colonnes + c] = Derriere(Marshal.ReadInt32(bits, (y * visible.Width + x) * 4), dessin[r * colonnes + c]);
                    }
            }
            finally
            {
                if (avant != IntPtr.Zero) SelectObject(memoire, avant);
                if (image != IntPtr.Zero) DeleteObject(image);
                DeleteDC(memoire);
                ReleaseDC(IntPtr.Zero, ecran);
            }

            return clartes;
        }

        /// <summary>Clarté du Bureau en un point, d'après ce qui est affiché et ce qu'on a dessiné devant.</summary>
        internal static float Derriere(int affiche, int dessin)
        {
            int a = (dessin >> 24) & 255;
            if (a > 235) return float.NaN; // trop opaque : le moindre arrondi fausserait tout
            float reste = 1 - a / 255f;
            float r = Courbes.Borner((((affiche >> 16) & 255) - ((dessin >> 16) & 255)) / reste, 0, 255);
            float v = Courbes.Borner((((affiche >> 8) & 255) - ((dessin >> 8) & 255)) / reste, 0, 255);
            float b = Courbes.Borner(((affiche & 255) - (dessin & 255)) / reste, 0, 255);
            return 0.299f * r + 0.587f * v + 0.114f * b;
        }

        [StructLayout(LayoutKind.Sequential)] private struct Zones { public int Options, Actif; public IntPtr Zone; public int Transition; }
        [StructLayout(LayoutKind.Sequential)] private struct Alimentation { public byte Secteur, Batterie, Pourcent, Economie; public int Reste, Total; }
        [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out Alimentation a);
        [StructLayout(LayoutKind.Sequential)] private struct Composition { public int Attribut; public IntPtr Donnees, Taille; }

        [DllImport("dwmapi.dll")] private static extern int DwmEnableBlurBehindWindow(IntPtr h, ref Zones b);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attribut, ref int valeur, int taille);
        [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr h, ref Composition d);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr apres, int x, int y, int l, int ht, uint options);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint sorte);
        [DllImport("gdi32.dll")] private static extern int GetPixel(IntPtr dc, int x, int y);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int g, int h, int d, int b);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool GdiFlush();
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr vers, int x, int y, int l, int h, IntPtr depuis, int x1, int y1, uint operation);
    }

    /// <summary>
    /// L'image complète de la fenêtre. Sous Windows, elle est copiée telle quelle à l'écran, opacité comprise :
    /// c'est cette opacité qui laisse voir le Bureau.
    /// </summary>
    internal sealed class Toile : IDisposable
    {
        public readonly Bitmap Image;
        private readonly int _w, _h;
        private readonly IntPtr _bits, _dib;
        private IntPtr _dc, _avant;
        private Bitmap _melange; // pour les essais avec un faux Bureau

        public Toile(int w, int h)
        {
            _w = w;
            _h = h;
            if (Systeme.Windows)
            {
                _dc = CreateCompatibleDC(IntPtr.Zero);
                _dib = CreerImage(_dc, w, h, out _bits);
                if (_dib != IntPtr.Zero)
                {
                    _avant = SelectObject(_dc, _dib);
                    Image = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, _bits);
                    return;
                }

                DeleteDC(_dc);
                _dc = IntPtr.Zero;
            }

            Image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        }

        public static IntPtr CreerImage(IntPtr dc, int w, int h, out IntPtr bits)
        {
            var e = new Entete { Taille = 40, L = w, H = -h, Plans = 1, Bits = 32 }; // hauteur négative : première ligne en haut
            return CreateDIBSection(dc, ref e, 0, out bits, IntPtr.Zero, 0);
        }

        public void Envoyer(Graphics ecran, Rectangle zone)
        {
            if (_dc != IntPtr.Zero)
            {
                IntPtr dc = ecran.GetHdc();
                try { BitBlt(dc, zone.X, zone.Y, zone.Width, zone.Height, _dc, zone.X, zone.Y, 0x00CC0020); }
                finally { ecran.ReleaseHdc(dc); }
                return;
            }

            Bitmap image = Image;
            if (Theme.Transparent && Vitre.FauxBureau != null)
            {
                if (_melange == null) _melange = new Bitmap(_w, _h, PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(_melange))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(Vitre.FauxBureau, zone, zone.X, zone.Y, zone.Width, zone.Height, GraphicsUnit.Pixel);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.DrawImage(Image, zone, zone.X, zone.Y, zone.Width, zone.Height, GraphicsUnit.Pixel);
                }

                image = _melange;
            }

            ecran.CompositingMode = CompositingMode.SourceCopy;
            ecran.InterpolationMode = InterpolationMode.NearestNeighbor;
            ecran.DrawImage(image, zone, zone.X, zone.Y, zone.Width, zone.Height, GraphicsUnit.Pixel);
        }

        // --- lecture et écriture directes des points ------------------------------------

        public static int[] Lire(Bitmap b, Rectangle z)
        {
            var px = new int[z.Width * z.Height];
            // L'image entière est verrouillée, sans copie : hors de Windows, un morceau serait relu au mauvais endroit.
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            for (int j = 0; j < z.Height; j++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)(z.Y + j) * d.Stride + 4L * z.X), px, j * z.Width, z.Width);
            b.UnlockBits(d);
            return px;
        }

        public static void Ecrire(Bitmap b, Rectangle z, int[] px)
        {
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            for (int j = 0; j < z.Height; j++) Marshal.Copy(px, j * z.Width, new IntPtr(d.Scan0.ToInt64() + (long)(z.Y + j) * d.Stride + 4L * z.X), z.Width);
            b.UnlockBits(d);
        }

        /// <summary>Mélange deux points, opacité comprise. 0 : le premier, 1 : le second.</summary>
        public static int Melanger(int a, int b, float part)
        {
            int k = (int)(part * 256 + 0.5f), l = 256 - k;
            uint x = (uint)a, y = (uint)b;
            uint rb = (((x & 0x00FF00FF) * (uint)l + (y & 0x00FF00FF) * (uint)k + 0x00800080) >> 8) & 0x00FF00FF;
            uint av = ((((x >> 8) & 0x00FF00FF) * (uint)l + ((y >> 8) & 0x00FF00FF) * (uint)k + 0x00800080)) & 0xFF00FF00;
            return unchecked((int)(rb | av));
        }

        public void Dispose()
        {
            Image.Dispose();
            if (_melange != null) _melange.Dispose();
            if (_dc == IntPtr.Zero) return;
            SelectObject(_dc, _avant);
            DeleteObject(_dib);
            DeleteDC(_dc);
            _dc = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Entete
        {
            public int Taille, L, H;
            public short Plans, Bits;
            public int Compression, Octets, ParMetreX, ParMetreY, Couleurs, Importantes;
            public int Palette;
        }

        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref Entete e, uint usage, out IntPtr bits, IntPtr section, uint decalage);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr vers, int x, int y, int l, int h, IntPtr depuis, int x1, int y1, uint operation);
    }

    /// <summary>Floute un morceau d'image, opacité comprise.</summary>
    internal static class Flou
    {
        public static int[] Reduire(Bitmap source, Rectangle z, int n)
        {
            // On prend un peu plus large que la zone, pour que ses bords soient flous comme le reste.
            Rectangle large = Rectangle.Intersect(Rectangle.Inflate(z, 6 * n, 6 * n), new Rectangle(0, 0, source.Width, source.Height));
            int[] px = Toile.Lire(source, large);
            int w = (large.Width + n - 1) / n, h = (large.Height + n - 1) / n;
            var c = new float[4][];
            for (int k = 0; k < 4; k++) c[k] = new float[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    int s0 = 0, s1 = 0, s2 = 0, s3 = 0, nombre = 0;
                    for (int y = j * n; y < Math.Min(large.Height, (j + 1) * n); y++)
                        for (int x = i * n; x < Math.Min(large.Width, (i + 1) * n); x++)
                        {
                            int p = px[y * large.Width + x];
                            s0 += p & 255;
                            s1 += (p >> 8) & 255;
                            s2 += (p >> 16) & 255;
                            s3 += (p >> 24) & 255;
                            nombre++;
                        }

                    c[0][j * w + i] = s0 / (float)nombre;
                    c[1][j * w + i] = s1 / (float)nombre;
                    c[2][j * w + i] = s2 / (float)nombre;
                    c[3][j * w + i] = s3 / (float)nombre;
                }

            for (int k = 0; k < 4; k++)
                for (int passe = 0; passe < 3; passe++)
                    c[k] = Lisser(Lisser(c[k], w, h, 1, w), h, w, w, 1);

            // Puis on agrandit, en glissant d'un point à l'autre.
            var r = new int[z.Width * z.Height];
            var x0 = new int[z.Width];
            var fx = new float[z.Width];
            for (int i = 0; i < z.Width; i++)
            {
                float x = (z.X - large.X + i + 0.5f) / n - 0.5f;
                x0[i] = Math.Max(0, Math.Min(w - 2, (int)Math.Floor(x)));
                fx[i] = Courbes.Borner(x - x0[i], 0, 1);
            }

            for (int j = 0; j < z.Height; j++)
            {
                float y = (z.Y - large.Y + j + 0.5f) / n - 0.5f;
                int y0 = Math.Max(0, Math.Min(h - 2, (int)Math.Floor(y)));
                float fy = Courbes.Borner(y - y0, 0, 1);
                for (int i = 0; i < z.Width; i++)
                {
                    int a = y0 * w + x0[i], b = a + (w > 1 ? 1 : 0), d = a + (h > 1 ? w : 0), e = d + (w > 1 ? 1 : 0), v = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        float[] q = c[k];
                        float haut = q[a] + (q[b] - q[a]) * fx[i], bas = q[d] + (q[e] - q[d]) * fx[i];
                        v |= (int)(haut + (bas - haut) * fy + 0.5f) << (8 * k);
                    }

                    r[j * z.Width + i] = v;
                }
            }

            return r;
        }

        /// <summary>Moyenne de trois points le long d'une ligne ou d'une colonne.</summary>
        private static float[] Lisser(float[] s, int longueur, int lignes, int pas, int saut)
        {
            var r = new float[s.Length];
            for (int l = 0; l < lignes; l++)
                for (int i = 0; i < longueur; i++)
                {
                    int k = l * saut + i * pas;
                    r[k] = (s[i > 0 ? k - pas : k] + s[k] + s[i < longueur - 1 ? k + pas : k]) / 3;
                }

            return r;
        }
    }

    /// <summary>
    /// Vérifie à l'écran que la vitre marche : un petit carré se glisse derrière la fenêtre, dans la marge du bas.
    /// S'il ne se voit pas à travers, trois fois de suite, on passe au thème Classique. Le résultat est retenu :
    /// le contrôle ne se refait que si Windows change de version.
    /// </summary>
    internal sealed class ControleVitre : IDisposable
    {
        private readonly Form _fenetre;
        private readonly Scene _scene;
        private readonly Action<bool> _fin;
        private readonly Timer _t = new Timer();
        private Mire _mire;
        private Color _avant;
        private int _essais, _rates, _invisibles;
        private bool _flouLeve;

        public ControleVitre(Form fenetre, Scene scene, Action<bool> fin)
        {
            _fenetre = fenetre;
            _scene = scene;
            _fin = fin;
            _t.Tick += (s, e) => Etape();
        }

        public void Lancer()
        {
            Oublier();
            _essais = _rates = _invisibles = 0;
            Attendre(700); // le temps que l'ouverture de la fenêtre soit finie
        }

        public void Oublier()
        {
            _t.Stop();
            if (_mire != null) _mire.Dispose();
            _mire = null;
            RemettreFlou();
        }

        /// <summary>Le flou de Windows efface une si petite mire : il est levé le temps du contrôle.</summary>
        private void RemettreFlou()
        {
            if (!_flouLeve) return;
            _flouLeve = false;
            if (!_fenetre.IsDisposed && _fenetre.IsHandleCreated) Vitre.Teinter(_fenetre.Handle, Vitre.Floutee ? 3 : 0);
        }

        private void Attendre(int ms)
        {
            _t.Stop();
            _t.Interval = ms;
            _t.Start();
        }

        private void Etape()
        {
            _t.Stop();
            if (_fenetre.IsDisposed || !Vitre.Active) return;
            try
            {
                int d = Echelle.D(12);
                var local = new Point(d, _scene.Height - d);
                Point p = _scene.PointToScreen(local);
                bool libre = _fenetre.Visible && _fenetre.WindowState != FormWindowState.Minimized
                    && SystemInformation.VirtualScreen.Contains(p) && Vitre.EstDevant(_fenetre.Handle, p);
                Color? vu = libre ? Vitre.Lire(p) : null;
                if (!vu.HasValue)
                {
                    // Une autre fenêtre est devant, ou la nôtre est réduite : on réessaie plus tard.
                    RemettreFlou();
                    if (_mire != null)
                    {
                        _mire.Dispose();
                        _mire = null;
                        if (++_rates >= 3)
                        {
                            Vitre.Etat = "pas pu vérifier";
                            return;
                        }
                    }

                    if (++_essais < 60) Attendre(2000);
                    return;
                }

                if (_mire == null)
                {
                    if (Vitre.Floutee && !_flouLeve)
                    {
                        _flouLeve = true;
                        Vitre.Teinter(_fenetre.Handle, 0);
                        Attendre(200);
                        return;
                    }

                    int dessin = _scene.PointDessine(local);
                    _avant = vu.Value;
                    _mire = new Mire { BackColor = Contraire(_avant, dessin) };
                    int c = Echelle.D(12);
                    IntPtr h = _mire.Handle;
                    Vitre.GlisserDessous(h, _fenetre.Handle, new Rectangle(p.X - c / 2, p.Y - c / 2, c, c));
                    Attendre(150);
                    return;
                }

                _mire.Dispose();
                _mire = null;
                int ecart = Math.Max(Math.Abs(vu.Value.R - _avant.R), Math.Max(Math.Abs(vu.Value.G - _avant.G), Math.Abs(vu.Value.B - _avant.B)));
                if (ecart >= 30)
                {
                    RemettreFlou();
                    Vitre.Etat = "on voit à travers";
                    _fin(true);
                    return;
                }

                if (++_invisibles < 3)
                {
                    Attendre(600);
                    return;
                }

                RemettreFlou();
                Vitre.Etat = "refusée par ce Windows, thème Classique à la place";
                _fin(false);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Contrôle du verre", e);
            }
        }

        /// <summary>Une couleur bien différente de ce qu'il y a derrière en ce moment.</summary>
        internal static Color Contraire(Color vu, int dessin)
        {
            float reste = Math.Max(0.1f, 1 - ((dessin >> 24) & 255) / 255f);
            return Color.FromArgb(
                Decaler((vu.R - ((dessin >> 16) & 255)) / reste),
                Decaler((vu.G - ((dessin >> 8) & 255)) / reste),
                Decaler((vu.B - (dessin & 255)) / reste));
        }

        private static int Decaler(float v)
        {
            v = Courbes.Borner(v, 0, 255);
            return (int)(v < 128 ? v + 80 : v - 80);
        }

        public void Dispose()
        {
            Oublier();
            _t.Dispose();
        }

        private sealed class Mire : Form
        {
            public Mire()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                Size = new Size(6, 6);
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams p = base.CreateParams;
                    p.ExStyle |= 0x80 | 0x8000000; // hors de la barre des tâches, sans focus
                    return p;
                }
            }
        }
    }

    /// <summary>
    /// Regarde de temps en temps si le Bureau est clair ou sombre derrière chaque carte, pour fumer le verre
    /// juste ce qu'il faut. Ne lit jamais l'écran pendant un jeu, ni quand la fenêtre est cachée.
    /// </summary>
    internal sealed class Regard : IDisposable
    {
        private const int Rapide = 700, Lent = 2500;
        private readonly Scene _scene;
        private readonly Func<bool> _permis;
        private readonly Timer _t = new Timer { Interval = Rapide };
        private Rectangle _place;
        private int _calme;
        private bool _enCours;

        public Regard(Scene scene, Func<bool> permis)
        {
            _scene = scene;
            _permis = permis;
            _t.Tick += (s, e) => Regarder();
            _t.Start();
        }

        private void Regarder()
        {
            if (_enCours || !Theme.Transparent || !_scene.Visible || _scene.Width < 50 || _scene.Height < 50 || !_permis()) return;
            if (!Systeme.Windows)
            {
                if (Vitre.FauxBureau != null) _scene.Mesurer(FausseGrille());
                return;
            }

            var ici = new Rectangle(_scene.PointToScreen(Point.Empty), _scene.Size);
            _calme = ici == _place ? _calme + 1 : 0;
            _place = ici;
            _t.Interval = _calme < 6 ? Rapide : Lent;

            int[] dessin = _scene.Grille();
            if (dessin == null) return;
            _enCours = true;
            ThreadPool.QueueUserWorkItem(o =>
            {
                float[] clartes = null;
                try
                {
                    Thread.Sleep(40); // la dernière image dessinée arrive à l'écran un peu après
                    clartes = Vitre.Regarder(ici.Location, dessin, Scene.Colonnes, Scene.Rangees, ici.Width, ici.Height);
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Clarté du Bureau", e);
                }

                try
                {
                    _scene.BeginInvoke(new Action(() =>
                    {
                        _enCours = false;
                        // Déplacée entre-temps : la mesure ne vaut plus rien.
                        if (clartes != null && Theme.Transparent && ici.Location == _scene.PointToScreen(Point.Empty) && ici.Size == _scene.Size) _scene.Mesurer(clartes);
                    }));
                }
                catch (InvalidOperationException)
                {
                    // La fenêtre vient de se fermer.
                }
            });
        }

        internal float[] FausseGrille()
        {
            var l = new float[Scene.Colonnes * Scene.Rangees];
            for (int r = 0; r < Scene.Rangees; r++)
                for (int c = 0; c < Scene.Colonnes; c++)
                {
                    Point p = Scene.PointDeGrille(c, r, Scene.Colonnes, Scene.Rangees, _scene.Width, _scene.Height);
                    if (p.X >= Vitre.FauxBureau.Width || p.Y >= Vitre.FauxBureau.Height) { l[r * Scene.Colonnes + c] = float.NaN; continue; }
                    Color b = Vitre.FauxBureau.GetPixel(p.X, p.Y);
                    l[r * Scene.Colonnes + c] = 0.299f * b.R + 0.587f * b.G + 0.114f * b.B;
                }

            return l;
        }

        public void Dispose()
        {
            _t.Dispose();
        }
    }
}
