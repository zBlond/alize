using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Alize
{
    /// <summary>
    /// Petite vitre posée au-dessus du jeu : processeur, carte graphique, ventilos.
    /// C'est une simple fenêtre transparente aux clics. Alizé n'entre jamais dans le jeu.
    /// </summary>
    internal sealed class Superposition : Form
    {
        private const int Marge = 16;
        private string _cle = "";

        public Superposition()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = Langue.T("Alizé, températures");
            Size = new Size(10, 10);
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                if (Systeme.Windows) p.ExStyle |= 0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000; // en couches, traversée par les clics, au-dessus, hors de la barre des tâches, sans focus
                return p;
            }
        }

        private struct Case
        {
            public string Nom, Valeur;
            public Color Couleur;
        }

        private static List<Case> Contenu(Instantane i)
        {
            var l = new List<Case>();
            foreach (Famille f in new[] { Famille.Processeur, Famille.CarteGraphique })
            {
                Mesure m = i.Mesure(f);
                if (m == null || !m.Valeur.HasValue) continue;
                l.Add(new Case { Nom = f == Famille.Processeur ? Langue.T("Processeur") : Langue.T("Graphique"), Valeur = Francais.Degres(m.Valeur), Couleur = Theme.PourTemperature(m.Valeur, f) });
            }

            List<VueVentilo> v = i.Ventilos.Where(x => !x.Graphique && x.Pourcent.HasValue).ToList();
            if (v.Count > 0) l.Add(new Case { Nom = Langue.T("Ventilos"), Valeur = Math.Round(v.Max(x => x.Pourcent.Value)) + Langue.T(" %"), Couleur = v.Any(x => x.Etat == EtatVentilo.Arrete) ? Theme.Alerte : Theme.Texte });
            return l;
        }

        /// <summary>Dessine la vitre à la taille de son contenu. L'ombre dépasse, d'où la marge autour.</summary>
        public static Bitmap Dessiner(Instantane i)
        {
            List<Case> cases = Contenu(i);
            Bitmap image = null;
            Echelle.SansZoom(() =>
            {
                Font nom = Police.De(13, 400), valeur = Police.De(15, 600);
                float x = Echelle.D(Marge) + Echelle.D(14), h = Echelle.D(34);
                var places = new List<float[]>();
                foreach (Case c in cases)
                {
                    float ln = Metre.Largeur(c.Nom, nom) + 2, lv = Math.Max(Metre.Largeur(c.Valeur, valeur) + 2, Metre.Largeur("88°", valeur) + 2);
                    places.Add(new[] { x, ln, lv });
                    x += ln + Echelle.D(6) + lv + Echelle.D(14);
                }

                int w = (int)Math.Ceiling(Math.Max(x, Echelle.D(60)) + Echelle.D(Marge)), t = (int)h + 2 * Echelle.D(Marge);
                image = new Bitmap(w, t, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(image))
                {
                    Peindre.Qualite(g);
                    float y = Echelle.D(Marge);
                    Relief.Vignette(g, new RectangleF(Echelle.D(Marge), y, w - 2 * Echelle.D(Marge), h), h / 2);
                    for (int k = 0; k < cases.Count; k++)
                    {
                        float[] p = places[k];
                        Peindre.Texte(g, cases[k].Nom, nom, Theme.Secondaire, new RectangleF(p[0], y, p[1] + 4, h));
                        Peindre.Texte(g, cases[k].Valeur, valeur, cases[k].Couleur, new RectangleF(p[0] + p[1] + Echelle.D(6), y, p[2] + 4, h));
                    }
                }
            });
            return image;
        }

        /// <summary>Met la vitre à jour dans le coin choisi de l'écran où se passe le jeu.</summary>
        public void Montrer(Instantane i, int coin, Rectangle ecran)
        {
            Montrer(i, coin + "|" + ecran, t => new Point(coin % 2 == 0 ? ecran.Left : ecran.Right - t.Width, coin < 2 ? ecran.Top : ecran.Bottom - t.Height));
        }

        /// <summary>À la place de la petite fenêtre : même image, même endroit, mais les clics vont au jeu.</summary>
        public void Montrer(Instantane i, string ou, Func<Size, Point> place)
        {
            string cle = ou + "|" + Cle(i);
            if (cle != _cle || !Visible)
            {
                _cle = cle;
                using (Bitmap b = Dessiner(i))
                {
                    Point p = place(b.Size);
                    if (!IsHandleCreated) CreateHandle();
                    Afficher(this, b, p.X, p.Y);
                }

                if (!Visible) Show();
            }

            if (!Systeme.Windows) return;
            // Certains jeux repassent devant : on se remet au-dessus, sans prendre le clavier.
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        }

        public void Cacher()
        {
            _cle = "";
            if (Visible) Hide();
        }

        /// <summary>
        /// Faut-il l'afficher ? Le réglage « Voir les températures » décide. Sans lui, la petite fenêtre ouverte vaut demande,
        /// sauf sur Valorant : son anti-triche est trop strict pour y poser quoi que ce soit sans un choix clair.
        /// </summary>
        internal static bool Voulue(bool reglage, bool petite, bool enJeu, string cleJeu, bool? force)
        {
            if (reglage) return force ?? enJeu;
            return petite && enJeu && !(cleJeu ?? "").StartsWith("valorant", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Change seulement quand ce qui est affiché change.</summary>
        internal static string Cle(Instantane i)
        {
            return Theme.Couleur + "|" + string.Join("|", Contenu(i).Select(c => c.Nom + c.Valeur + c.Couleur.ToArgb()).ToArray());
        }

        /// <summary>Donne à une fenêtre la forme et la transparence de l'image.</summary>
        internal static void Afficher(Form f, Bitmap b, int x, int y)
        {
            if (Systeme.Windows)
            {
                Poser(f.Handle, b, x, y);
                return;
            }

            // Pour les essais hors de Windows : une fenêtre ordinaire avec la même image.
            f.Bounds = new Rectangle(x, y, b.Width, b.Height);
            var fond = new Bitmap(b.Width, b.Height);
            using (Graphics g = Graphics.FromImage(fond))
            {
                g.Clear(Color.FromArgb(70, 96, 82));
                g.DrawImageUnscaled(b, 0, 0);
            }

            f.BackgroundImage = fond;
        }

        private static void Poser(IntPtr fenetre, Bitmap b, int x, int y)
        {
            IntPtr ecran = GetDC(IntPtr.Zero), memoire = CreateCompatibleDC(ecran), image = IntPtr.Zero, avant = IntPtr.Zero;
            try
            {
                image = b.GetHbitmap(Color.FromArgb(0));
                avant = SelectObject(memoire, image);
                var taille = new Taille { L = b.Width, H = b.Height };
                var origine = new Coin();
                var place = new Coin { X = x, Y = y };
                var melange = new Melange { Operation = 0, Options = 0, Opacite = 255, Format = 1 };
                if (!UpdateLayeredWindow(fenetre, ecran, ref place, ref taille, memoire, ref origine, 0, ref melange, 2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                if (avant != IntPtr.Zero) SelectObject(memoire, avant);
                if (image != IntPtr.Zero) DeleteObject(image);
                DeleteDC(memoire);
                ReleaseDC(IntPtr.Zero, ecran);
            }
        }

        internal static bool CouvreEssai; // hors de Windows, pour les essais

        /// <summary>Vrai si la fenêtre active remplit l'écran où se trouve la nôtre : on n'en voit plus rien.</summary>
        public static bool Couvre(Form f)
        {
            if (!Systeme.Windows) return CouvreEssai;
            IntPtr h = GetForegroundWindow();
            Cadre r;
            if (h == IntPtr.Zero || h == f.Handle || !GetWindowRect(h, out r)) return false;
            Screen e = Screen.FromHandle(h);
            return e.Equals(Screen.FromControl(f)) && r.G <= e.Bounds.Left && r.H <= e.Bounds.Top && r.D >= e.Bounds.Right && r.B >= e.Bounds.Bottom;
        }

        /// <summary>Écran où se trouve la fenêtre active, donc le jeu.</summary>
        public static Rectangle EcranActif()
        {
            try
            {
                if (Systeme.Windows)
                {
                    IntPtr h = GetForegroundWindow();
                    if (h != IntPtr.Zero) return Screen.FromHandle(h).Bounds;
                }
            }
            catch (Exception e)
            {
                Journal.Ecrire("Écran du jeu", e);
            }

            return Screen.PrimaryScreen.Bounds;
        }

        [StructLayout(LayoutKind.Sequential)] private struct Coin { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Cadre { public int G, H, D, B; }
        [StructLayout(LayoutKind.Sequential)] private struct Taille { public int L, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Melange { public byte Operation, Options, Opacite, Format; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr h, IntPtr ecran, ref Coin place, ref Taille taille, IntPtr source, ref Coin origine, int cle, ref Melange melange, int options);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Cadre r);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr apres, int x, int y, int l, int ht, uint options);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    }
}
