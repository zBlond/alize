using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace Alize
{
    /// <summary>Tout ce qui se dessine sur une page : texte, bouton, graphique...</summary>
    internal abstract class Element
    {
        public Scene Scene;
        public RectangleF Zone; // en pixels, dans le repère de la page
        public bool Visible = true;
        public string Bulle;    // au survol, pour une icône sans texte ou un détail en direct
        public string Aide;     // explication, dans la fenêtre « Infos » de sa carte
        public string Sujet;    // ce qu'elle explique, si ce n'est pas Nom
        public string Nom = ""; // lu par les lecteurs d'écran
        public AccessibleRole Role = AccessibleRole.StaticText;

        internal float Survol;
        internal bool Enfonce;
        private bool _actif = true;

        public bool Actif
        {
            get { return _actif; }
            set
            {
                if (_actif == value) return;
                _actif = value;
                Redessiner();
            }
        }

        public virtual bool Cliquable { get { return false; } }
        public virtual string Valeur { get { return null; } }
        public virtual bool Coche { get { return false; } }

        public abstract void Dessiner(Graphics g);

        public virtual void Activer() { }
        public virtual void Presser(PointF p) { }
        public virtual void Deplacer(PointF p, bool appuye) { }
        public virtual void Relacher(PointF p) { }
        public virtual void Sortir() { }
        public virtual bool Touche(Keys k) { return false; }

        /// <summary>Fait avancer une animation. Renvoie vrai tant qu'elle n'est pas finie.</summary>
        public virtual bool Animer(float dt) { return false; }

        protected static int D(float v)
        {
            return Echelle.D(v);
        }

        public void Redessiner()
        {
            if (Scene != null) Scene.Invalider(this);
        }

        protected Color Encre(Color normale)
        {
            return Actif ? normale : Theme.Eteint;
        }
    }

    internal sealed class Carte
    {
        public RectangleF Zone;
        public bool Principale;  // porte la grande image
        public RectangleF Image; // place du ventilateur, sur la page comme Zone
        public float Fumee = 0.6f;
        public bool Visible = true;
    }

    /// <summary>Une page : des cartes, et des éléments posés dessus.</summary>
    internal abstract class Page
    {
        public readonly List<Carte> Cartes = new List<Carte>();
        public readonly List<Element> Elements = new List<Element>();
        public Scene Scene;
        public float Hauteur;
        public float Defilement;

        protected static int D(float v)
        {
            return Echelle.D(v);
        }

        /// <summary>Place tout pour une largeur donnée, et renvoie la hauteur occupée.</summary>
        public abstract float Disposer(float largeur);

        public virtual void Montrer(Instantane i) { }

        public virtual void Ouvrir() { }

        protected T Ajouter<T>(T e) where T : Element
        {
            Elements.Add(e);
            e.Scene = Scene;
            return e;
        }

        protected Carte AjouterCarte(bool principale = false)
        {
            var c = new Carte { Principale = principale };
            Cartes.Add(c);
            return c;
        }

        public void Relier(Scene s)
        {
            Scene = s;
            foreach (Element e in Elements) e.Scene = s;
        }

        protected static float Mesurer(string texte, int taille, int graisse)
        {
            return Metre.Largeur(texte, Police.De(taille, graisse));
        }

    }

    /// <summary>Mesure des textes sans avoir besoin d'une fenêtre.</summary>
    internal static class Metre
    {
        private static readonly Bitmap Image = new Bitmap(1, 1);
        private static readonly Graphics G = Graphics.FromImage(Image);

        public static float Largeur(string texte, Font f)
        {
            return Peindre.Largeur(G, texte, f);
        }

        public static float Hauteur(string texte, Font f, float largeur)
        {
            return Peindre.Hauteur(G, texte, f, largeur);
        }

        /// <summary>Le texte entier s'il tient, sinon son début suivi de trois points.</summary>
        public static string Abreger(string texte, Font f, float largeur)
        {
            if (Largeur(texte, f) <= largeur) return texte;
            int n = texte.Length;
            while (n > 1 && Largeur(texte.Substring(0, n).TrimEnd() + "…", f) > largeur) n--;
            return texte.Substring(0, n).TrimEnd() + "…";
        }
    }

    /// <summary>Fenêtre pleine posée au centre de la page. Rien d'autre ne répond tant qu'elle est ouverte.</summary>
    internal abstract class Dialogue : Page
    {
        public float LargeurVoulue = 520;
        public RectangleF Cadre;

        /// <summary>Touche Échap. Renvoie vrai si la fenêtre peut se fermer comme ça.</summary>
        public abstract void Annuler();
    }

    /// <summary>
    /// Le seul contrôle de la fenêtre : il dessine le fond, les cartes et les éléments en une fois,
    /// et s'occupe de la souris, du clavier, du défilement et des lecteurs d'écran.
    /// </summary>
    internal sealed class Scene : Control
    {
        private readonly Fond _fond = new Fond();
        private readonly List<Element> _fixes = new List<Element>();
        private readonly Timer _animation = new Timer { Interval = 15 };
        private readonly Timer _attenteBulle = new Timer { Interval = 450 };
        private readonly Timer _finAvis = new Timer { Interval = 5000 };
        private readonly Timer _finTaille = new Timer { Interval = 140 };
        private readonly TextBox _champ = new TextBox { BorderStyle = BorderStyle.None, Visible = false, MaxLength = 30 };

        private Bitmap _decor;  // le fond et les cartes
        private Toile _toile;   // l'image complète, avant de l'envoyer à l'écran d'un coup
        private bool _decorPerime = true;
        private Page _page;
        private Dialogue _dialogue;
        private Element _survole, _presse, _focus;
        private bool _clavier;
        private float _cible;
        private DateTime _avant;
        private bool _bulle;
        private string _avis;
        private float _prise = -1; // point où l'on tient la barre de défilement
        private Action<string> _finChamp;

        // liste déroulante
        private string[] _choix;
        private RectangleF _zoneChoix;
        private int _choixSurvole = -1, _choixCoche;
        private Action<int> _suiteChoix;

        // points où l'on regarde le Bureau derrière la fenêtre
        public const int Colonnes = 64, Rangees = 40;
        private readonly Timer _fumees = new Timer { Interval = 60 };
        private CadreChamp _cadreChamp;

        public bool SansCadre;       // la barre de titre de Windows est retirée : le bandeau la remplace
        public Action DialogueChange;
        public Action TailleFinie;   // la fenêtre vient de finir de changer de taille

        // le dialogue est posé sur la page, floutée une fois pour toutes à son ouverture
        private int[] _depoli;
        private Rectangle _zoneDepoli;

        public float HautPage;       // là où commence le contenu, sous les onglets
        public Action<float> DisposerFixes;

        public Scene()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque | ControlStyles.Selectable, true);
            Dock = DockStyle.Fill;
            TabStop = true;
            AccessibleRole = AccessibleRole.Client;
            _animation.Tick += (s, e) => Avancer();
            _attenteBulle.Tick += (s, e) =>
            {
                _attenteBulle.Stop();
                _bulle = _survole != null && !string.IsNullOrEmpty(_survole.Bulle);
                if (_bulle) Invalidate();
            };
            _finAvis.Tick += (s, e) =>
            {
                _finAvis.Stop();
                _avis = null;
                Invalidate();
            };
            _finTaille.Tick += (s, e) =>
            {
                _finTaille.Stop();
                Relief.EnMouvement = false;
                Reorganiser();
                if (TailleFinie != null) TailleFinie();
            };
            _fumees.Tick += (s, e) => AvancerFumees();
            _champ.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) FinirChamp(true);
                else if (e.KeyCode == Keys.Escape) FinirChamp(false);
                else return;
                e.Handled = e.SuppressKeyPress = true;
            };
            _champ.LostFocus += (s, e) => FinirChamp(true);
            Controls.Add(_champ);
        }

        private static int D(float v)
        {
            return Echelle.D(v);
        }

        // --- contenu ---------------------------------------------------------------

        public Page PageOuverte { get { return _page; } }
        public Dialogue DialogueOuvert { get { return _dialogue; } }

        public void AjouterFixe(Element e)
        {
            e.Scene = this;
            _fixes.Add(e);
        }

        private int _preparations; // plus de zéro : la page change, l'écran garde l'image d'avant
        private bool _nouvelle;

        /// <summary>
        /// Prépare tout, puis redessine la fenêtre en une seule fois. Dès que l'interface attend quelque chose (un fichier, Windows),
        /// Windows peut réclamer le dessin d'un morceau : sans cette garde, on verrait un bout de la nouvelle page sur l'ancienne.
        /// </summary>
        public void EnUneFois(Action preparer)
        {
            _preparations++;
            try
            {
                preparer();
            }
            finally
            {
                _preparations--;
                if (_preparations == 0)
                {
                    // Sur une page qui s'ouvre, chaque choix est déjà à sa place : rien ne glisse sans qu'on ait cliqué.
                    if (_nouvelle && _page != null)
                        foreach (Element e in _page.Elements) e.Animer(1);
                    _nouvelle = false;
                    Rafraichir();
                }
            }
        }

        public void Montrer(Page p)
        {
            EnUneFois(() =>
            {
                FinirChamp(true);
                FermerChoix();
                if (_page != p) _focus = null;
                _page = p;
                p.Relier(this);
                p.Defilement = _cible = 0;
                _nouvelle = true;
                OublierSouris();
                p.Ouvrir();
                Reorganiser();
            });
        }

        public void Ouvrir(Dialogue d)
        {
            EnUneFois(() => Poser(d));
        }

        private void Poser(Dialogue d)
        {
            FinirChamp(true);
            FermerChoix();
            _dialogue = d;
            _depoli = null;
            if (DialogueChange != null) DialogueChange();
            _focus = null;
            OublierSouris();
            if (d != null)
            {
                d.Relier(this);
                d.Ouvrir();
            }

            Reorganiser();
        }

        public void FermerDialogue()
        {
            Ouvrir(null);
        }

        private void OublierSouris()
        {
            if (_survole != null) _survole.Survol = 0;
            _survole = _presse = null;
            _bulle = false;
        }

        /// <summary>À appeler quand la taille, le zoom ou le contenu ont changé.</summary>
        public void Reorganiser()
        {
            if (Width < 10 || Height < 10) return;
            if (DisposerFixes != null) DisposerFixes(Width);
            if (_page != null)
            {
                _page.Hauteur = _page.Disposer(Width);
                Page p = _page;
                float max = DefilementMax;
                p.Defilement = Math.Min(p.Defilement, max);
                _cible = Math.Min(_cible, max);
                _fond.Preparer(Width, Height);
                foreach (Carte c in p.Cartes) c.Fumee = FumeeVoulue(c);
            }

            foreach (Bandeau b in _fixes.OfType<Bandeau>()) b.Fumee = _fond.Fumee(b.Zone, Size);

            if (_dialogue != null)
            {
                float l = Math.Min(D(_dialogue.LargeurVoulue), Width - D(48));
                float h = _dialogue.Disposer(l);
                _dialogue.Hauteur = h;
                _dialogue.Cadre = Relief.Entier(new RectangleF((Width - l) / 2, Math.Max(D(24), (Height - h) / 2), l, h));
            }

            _decorPerime = true;
            _depoli = null;
            Invalidate();
        }

        /// <summary>Fumée qu'il faut à une carte, d'après ce qu'elle a derrière elle.</summary>
        private float FumeeVoulue(Carte c)
        {
            // Quand la page défile, la carte passe devant tout le fond : on prend le plus clair.
            RectangleF z = DefilementMax > 0
                ? new RectangleF(c.Zone.X, 0, c.Zone.Width, Height)
                : new RectangleF(c.Zone.X, c.Zone.Y + HautPage, c.Zone.Width, c.Zone.Height);
            return _fond.Fumee(z, Size);
        }

        /// <summary>Le Bureau a changé derrière la fenêtre : chaque verre fonce ou s'éclaircit en douceur.</summary>
        public void Mesurer(float[] clartes)
        {
            _fond.Mesurer(clartes);
            // Un fond d'écran animé bouge tout le temps : on ne suit que les vrais changements.
            bool change = _page != null && _page.Cartes.Any(c => c.Visible && Math.Abs(FumeeVoulue(c) - c.Fumee) > 0.039f)
                || _fixes.OfType<Bandeau>().Any(b => Math.Abs(_fond.Fumee(b.Zone, Size) - b.Fumee) > 0.039f);
            if (change) _fumees.Start();
        }

        private void AvancerFumees()
        {
            bool bouge = false;
            if (_page != null)
                foreach (Carte c in _page.Cartes) c.Fumee = Approcher(c.Fumee, FumeeVoulue(c), ref bouge);
            foreach (Bandeau b in _fixes.OfType<Bandeau>()) b.Fumee = Approcher(b.Fumee, _fond.Fumee(b.Zone, Size), ref bouge);
            if (bouge) Rafraichir();
            else _fumees.Stop();
            _depoli = null;
        }

        private static float Approcher(float v, float but, ref bool bouge)
        {
            if (Math.Abs(but - v) < 0.011f) return but;
            bouge = true;
            return v + Courbes.Borner(but - v, -0.06f, 0.06f);
        }

        /// <summary>Point de la fenêtre qui correspond à une case de la grille.</summary>
        public static Point PointDeGrille(int c, int r, int colonnes, int rangees, int w, int h)
        {
            return new Point((2 * c + 1) * w / (2 * colonnes), (2 * r + 1) * h / (2 * rangees));
        }

        /// <summary>Ce qu'on a dessiné aux points de la grille, opacité comprise. Null si rien n'est encore dessiné.</summary>
        public int[] Grille()
        {
            if (_toile == null || _toile.Image.Width != Width || _toile.Image.Height != Height) return null;
            var g = new int[Colonnes * Rangees];
            for (int r = 0; r < Rangees; r++)
            {
                int[] ligne = Toile.Lire(_toile.Image, new Rectangle(0, PointDeGrille(0, r, Colonnes, Rangees, Width, Height).Y, Width, 1));
                for (int c = 0; c < Colonnes; c++) g[r * Colonnes + c] = ligne[PointDeGrille(c, r, Colonnes, Rangees, Width, Height).X];
            }

            return g;
        }

        public int PointDessine(Point p)
        {
            if (_toile == null || p.X < 0 || p.Y < 0 || p.X >= _toile.Image.Width || p.Y >= _toile.Image.Height) return 0;
            return Toile.Lire(_toile.Image, new Rectangle(p.X, p.Y, 1, 1))[0];
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width < 10 || Height < 10) return; // fenêtre réduite dans la barre des tâches
            FermerChoix();
            FinirChamp(true);
            Echelle.Adapter(Width, Height);
            Relief.EnMouvement = _toile != null; // la première fois, on fait tout de suite au propre
            Reorganiser();
            _finTaille.Stop();
            if (Relief.EnMouvement) _finTaille.Start();
        }

        /// <summary>Couleur du fond tout en haut, pour le fin bord que Windows dessine autour de la fenêtre.</summary>
        public Color CouleurDuHaut()
        {
            if (Width < 10 || Height < 10) return Theme.Hex(0x0E0F13);
            _fond.Preparer(Width, Height);
            return _fond.Image.GetPixel(Width / 2, 1);
        }

        /// <summary>Fenêtre cachée : les grandes images ne servent plus, elles se referont à la réouverture.</summary>
        public void Liberer()
        {
            if (_decor != null) _decor.Dispose();
            if (_toile != null) _toile.Dispose();
            _decor = null;
            _toile = null;
            _depoli = null;
            _decorPerime = true;
        }

        public void Rafraichir()
        {
            _decorPerime = true;
            Invalidate();
        }

        private float DefilementMax
        {
            get { return _page == null ? 0 : Math.Max(0, _page.Hauteur + D(24) - (Height - HautPage)); }
        }

        /// <summary>Passe du repère de la page à celui de la fenêtre.</summary>
        private PointF Origine(Element e)
        {
            if (_dialogue != null && _dialogue.Elements.Contains(e)) return _dialogue.Cadre.Location;
            if (_fixes.Contains(e)) return PointF.Empty;
            return new PointF(0, HautPage - (_page == null ? 0 : (float)Math.Round(_page.Defilement)));
        }

        public RectangleF ZoneEcran(Element e)
        {
            PointF o = Origine(e);
            return new RectangleF(e.Zone.X + o.X, e.Zone.Y + o.Y, e.Zone.Width, e.Zone.Height);
        }

        public void Invalider(Element e)
        {
            if (!IsHandleCreated || !EstAffiche(e)) return;
            RectangleF z = RectangleF.Inflate(ZoneEcran(e), D(16), D(16));
            Invalidate(Rectangle.Ceiling(z));
        }

        /// <summary>Sous un dialogue, la page est figée : ses nombres ne se redessinent pas, ce serait refaire le flou à chaque seconde.</summary>
        private bool EstAffiche(Element e)
        {
            if (_dialogue != null && Theme.Transparent && _depoli != null && !_dialogue.Elements.Contains(e) && !(e is BoutonFenetre)) return false;
            return e.Visible && (_fixes.Contains(e) || (_page != null && _page.Elements.Contains(e)) || (_dialogue != null && _dialogue.Elements.Contains(e)));
        }

        // --- dessin ------------------------------------------------------------------

        private void PreparerDecor()
        {
            if (!_decorPerime && _decor != null && _decor.Width == Width && _decor.Height == Height) return;
            _decorPerime = false;
            _fond.Preparer(Width, Height);
            if (_decor == null || _decor.Width != Width || _decor.Height != Height)
            {
                if (_decor != null) _decor.Dispose();
                _decor = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            }

            using (Graphics g = Graphics.FromImage(_decor))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                Relief.Copier(g, _fond.Image, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
                if (_page == null) return;
                Peindre.Qualite(g);
                float dy = HautPage - (float)Math.Round(_page.Defilement);
                foreach (Carte c in _page.Cartes)
                {
                    if (!c.Visible) continue;
                    var z = new RectangleF(c.Zone.X, c.Zone.Y + dy, c.Zone.Width, c.Zone.Height);
                    if (z.Bottom < -D(30) || z.Top > Height + D(30)) continue;
                    Relief.Carte(g, z, c.Fumee);
                    if (c.Principale) ImageVentilo.Dessiner(g, z, new RectangleF(c.Image.X, c.Image.Y + dy, c.Image.Width, c.Image.Height));
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle clip = Rectangle.Intersect(e.ClipRectangle, ClientRectangle);
            if (clip.Width <= 0 || clip.Height <= 0) return;
            try
            {
                if (_preparations > 0)
                {
                    // Rien à recomposer : on rend l'image d'avant, entière. Tout sera redessiné à la fin de la préparation.
                    if (_toile != null && _toile.Image.Width == Width && _toile.Image.Height == Height) _toile.Envoyer(e.Graphics, clip);
                    return;
                }

                Composer(e.Graphics, clip);
            }
            catch (Exception ex)
            {
                // Une erreur de dessin ne doit pas laisser une croix rouge à la place de l'appli.
                if (!_erreurNotee) Journal.Ecrire("Dessin", ex);
                _erreurNotee = true;
            }
        }

        private bool _erreurNotee;

        private void Composer(Graphics ecran, Rectangle clip)
        {
            PreparerDecor();
            if (_toile == null || _toile.Image.Width != Width || _toile.Image.Height != Height)
            {
                if (_toile != null) _toile.Dispose();
                _toile = new Toile(Width, Height);
                clip = ClientRectangle;
            }

            Rectangle montre = clip;
            bool depolir = _dialogue != null && Theme.Transparent;
            if (depolir && _depoli == null) clip = ClientRectangle; // il faut toute la page pour la flouter

            using (Graphics g = Graphics.FromImage(_toile.Image))
            {
                g.SetClip(clip);
                DessinerPage(g, clip);
            }

            if (_page != null && _page.Defilement > 0.5f) Estomper(clip);
            using (Graphics g = Graphics.FromImage(_toile.Image))
            {
                g.SetClip(clip);
                Peindre.Qualite(g);
                DessinerDevant(g, clip);
                if (_dialogue != null)
                    using (var b = new SolidBrush(Color.FromArgb(135, 0, 0, 0))) g.FillRectangle(b, ClientRectangle);
            }

            if (depolir) Depolir(clip);
            using (Graphics g = Graphics.FromImage(_toile.Image))
            {
                g.SetClip(clip);
                Peindre.Qualite(g);
                DessinerDessus(g, clip);
            }

            _toile.Envoyer(ecran, montre);
        }

        private void DessinerPage(Graphics g, Rectangle clip)
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(_decor, clip, clip.X, clip.Y, clip.Width, clip.Height, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            Peindre.Qualite(g);

            if (_page != null) Dessiner(g, _page.Elements, clip);
        }

        private void DessinerDevant(Graphics g, Rectangle clip)
        {
            Dessiner(g, _fixes.Where(e => !(e is BoutonFenetre)).ToList(), clip);
            BarreDefilement(g);
        }

        /// <summary>Ce qui passe devant la page : le dialogue, les listes, les bulles, et toujours les boutons de la fenêtre.</summary>
        private void DessinerDessus(Graphics g, Rectangle clip)
        {
            foreach (Bandeau b in _fixes.OfType<Bandeau>()) b.DessinerCommandes(g);
            Dessiner(g, _fixes.Where(e => e is BoutonFenetre).ToList(), clip);
            if (_dialogue != null)
            {
                if (Theme.Transparent) Relief.Depoli(g, _dialogue.Cadre, D(18));
                else Relief.Dialogue(g, _dialogue.Cadre, D(18));
                Dessiner(g, _dialogue.Elements, clip);
            }

            if (_clavier && _focus != null && Focused)
            {
                RectangleF z = RectangleF.Inflate(ZoneEcran(_focus), D(_focus is Interrupteur || _focus is Reglette ? 9 : 3), D(_focus is Reglette ? 6 : 3));
                Peindre.Contour(g, z, Math.Min(z.Height / 2, D(20)), Theme.Ivoire, Math.Max(2, D(2)));
            }

            DessinerChoix(g);
            DessinerBulle(g);
            DessinerAvis(g);
        }

        /// <summary>
        /// Pose, sous le dialogue, la page réduite au huitième, floutée puis agrandie. C'est notre propre image :
        /// le flou de Windows ne concerne que ce qui est derrière la fenêtre.
        /// </summary>
        private void Depolir(Rectangle clip)
        {
            Rectangle cadre = Rectangle.Intersect(Rectangle.Round(_dialogue.Cadre), ClientRectangle);
            if (cadre.Width < 1 || cadre.Height < 1) return;
            if (_depoli == null || _zoneDepoli != cadre)
            {
                _zoneDepoli = cadre;
                _depoli = Flou.Reduire(_toile.Image, cadre, 8);
            }

            Rectangle z = Rectangle.Intersect(cadre, clip);
            if (z.Width < 1 || z.Height < 1) return;
            int[] page = Toile.Lire(_toile.Image, z);
            float rayon = D(18);
            for (int j = 0; j < z.Height; j++)
                for (int i = 0; i < z.Width; i++)
                {
                    int x = z.X + i - cadre.X, y = z.Y + j - cadre.Y, k = j * z.Width + i;
                    float part = Relief.Couverture(x + 0.5f, y + 0.5f, cadre.Width, cadre.Height, rayon);
                    page[k] = part >= 1 ? _depoli[y * cadre.Width + x] : Toile.Melanger(page[k], _depoli[y * cadre.Width + x], part);
                }

            Toile.Ecrire(_toile.Image, z, page);
        }

        private void Dessiner(Graphics g, List<Element> elements, Rectangle clip)
        {
            foreach (Element e in elements)
            {
                if (!e.Visible) continue;
                RectangleF z = ZoneEcran(e);
                if (!RectangleF.Inflate(z, D(16), D(16)).IntersectsWith(clip)) continue;
                PointF o = Origine(e);
                GraphicsState etat = g.Save();
                g.TranslateTransform((float)Math.Round(o.X), (float)Math.Round(o.Y));
                e.Dessiner(g);
                g.Restore(etat);
            }
        }

        /// <summary>Le contenu qui défile s'efface en passant sous les onglets.</summary>
        private void Estomper(Rectangle clip)
        {
            int bas = (int)HautPage, fondu = D(16);
            Rectangle z = Rectangle.Intersect(clip, new Rectangle(0, 0, Width, bas));
            if (z.Width <= 0 || z.Height <= 0) return;
            // Point par point : il faut aussi effacer l'opacité, pas seulement repeindre par-dessus.
            int[] fond = Toile.Lire(_fond.Image, z), page = Toile.Lire(_toile.Image, z);
            for (int j = 0; j < z.Height; j++)
            {
                float reste = Courbes.Borner((z.Y + j - (bas - fondu) + 0.5f) / fondu, 0, 1);
                for (int i = j * z.Width; i < (j + 1) * z.Width; i++) page[i] = Toile.Melanger(fond[i], page[i], reste);
            }

            Toile.Ecrire(_toile.Image, z, page);
        }

        private RectangleF Poignee
        {
            get
            {
                float max = DefilementMax;
                if (max <= 0) return RectangleF.Empty;
                float haut = HautPage, course = Height - haut - D(12);
                float h = Math.Max(D(40), course * (Height - haut) / (_page.Hauteur + D(24)));
                return new RectangleF(Width - D(24 - 6), haut + (course - h) * _page.Defilement / max, D(8), h);
            }
        }

        private void BarreDefilement(Graphics g)
        {
            RectangleF p = Poignee;
            if (p.IsEmpty) return;
            Relief.Bouton(g, p, p.Width / 2, Color.FromArgb(_prise >= 0 ? 120 : 84, 255, 255, 255), false, 0, _prise >= 0);
        }

        private void DessinerBulle(Graphics g)
        {
            if (!_bulle || _survole == null || _choix != null || string.IsNullOrEmpty(_survole.Bulle)) return;
            Font f = Police.De(13, 400);
            float max = D(290), l = Math.Min(max, Peindre.Largeur(g, _survole.Bulle, f) + 1);
            float h = Peindre.Hauteur(g, _survole.Bulle, f, l);
            RectangleF z = ZoneEcran(_survole);
            float w = l + D(26), t = h + D(18);
            float x = Math.Min(Math.Max(D(8), z.X + z.Width / 2 - w / 2), Width - w - D(8));
            float y = z.Bottom + D(9);
            if (y + t > Height - D(6)) y = z.Top - t - D(9);
            var r = new RectangleF(x, y, w, t);
            Relief.Dialogue(g, r, D(12));
            Peindre.Texte(g, _survole.Bulle, f, Theme.Texte, new RectangleF(r.X + D(13), r.Y + D(9), l + 2, h + 2), StringAlignment.Near, StringAlignment.Near, true);
        }

        private void DessinerAvis(Graphics g)
        {
            if (_avis == null) return;
            Font f = Police.De(15, 500);
            // En haut à droite, sous la barre : il ne cache ni le bouton qu'on vient de toucher, ni les onglets.
            float l = Math.Min(Width - 2 * D(24), Peindre.Largeur(g, _avis, f) + D(44));
            var r = new RectangleF(Width - D(24) - l, HautPage + D(8), l, D(42));
            Relief.Dialogue(g, r, r.Height / 2);
            Peindre.Texte(g, _avis, f, Theme.Texte, RectangleF.Inflate(r, -D(18), 0), StringAlignment.Center);
        }

        public void Dire(string texte)
        {
            _avis = texte;
            _finAvis.Stop();
            _finAvis.Start();
            Invalidate();
        }

        // --- liste déroulante ----------------------------------------------------------

        public void OuvrirChoix(Element sous, string[] choix, int coche, Action<int> suite)
        {
            RectangleF z = ZoneEcran(sous);
            Font f = Police.De(15, 500);
            float l = Math.Max(z.Width, choix.Max(c => Metre.Largeur(c, f)) + D(62));
            float h = choix.Length * D(36) + D(12);
            float y = z.Bottom + D(6);
            if (y + h > Height - D(8)) y = Math.Max(D(8), z.Top - h - D(6));
            _zoneChoix = new RectangleF(Math.Max(D(8), Math.Min(z.X, Width - l - D(8))), y, l, Math.Min(h, Height - D(16)));
            _choix = choix;
            _choixCoche = coche;
            _choixSurvole = _clavier ? Math.Max(0, coche) : -1;
            _suiteChoix = suite;
            _bulle = false;
            Invalidate();
        }

        private void FermerChoix()
        {
            if (_choix == null) return;
            _choix = null;
            _suiteChoix = null;
            Invalidate();
        }

        private void Choisir(int i)
        {
            Action<int> suite = _suiteChoix;
            FermerChoix();
            if (suite == null || i < 0 || i == _choixCoche) return;
            Sons.Jouer(Son.Clic);
            suite(i);
        }

        private RectangleF LigneChoix(int i)
        {
            float h = (_zoneChoix.Height - D(12)) / _choix.Length;
            return new RectangleF(_zoneChoix.X + D(6), _zoneChoix.Y + D(6) + i * h, _zoneChoix.Width - D(12), h);
        }

        private void DessinerChoix(Graphics g)
        {
            if (_choix == null) return;
            Relief.Dialogue(g, _zoneChoix, D(16));
            for (int i = 0; i < _choix.Length; i++)
            {
                RectangleF r = LigneChoix(i);
                bool coche = i == _choixCoche;
                if (coche) Relief.Choisi(g, RectangleF.Inflate(r, 0, -D(1)), D(12), 0, false);
                else if (i == _choixSurvole) Peindre.Remplir(g, RectangleF.Inflate(r, 0, -D(1)), D(12), Color.FromArgb(30, 255, 255, 255));
                Peindre.Texte(g, _choix[i], Police.De(15, 500), Theme.Texte, new RectangleF(r.X + D(14), r.Y, r.Width - D(28), r.Height));
            }
        }

        // --- champ de texte -------------------------------------------------------------

        public void Editer(Element sur, string texte, Action<string> fin)
        {
            RectangleF z = ZoneEcran(sur);
            _champ.Font = Police.De(15, 500);
            _champ.BackColor = Theme.Hex(0x2A2D37);
            _champ.ForeColor = Theme.Texte;
            _champ.Text = texte;
            _champ.AccessibleName = sur.Nom;
            int h = _champ.PreferredHeight;
            var place = new Rectangle((int)z.X + D(14), (int)(z.Y + (z.Height - h) / 2), Math.Max(D(60), (int)z.Width - D(28)), h);
            if (Theme.Transparent && Systeme.Windows)
            {
                // Windows dessine ce champ sans opacité : dans la vitre, on lirait le Bureau à travers. Il a donc sa petite fenêtre pleine.
                if (_cadreChamp == null) _cadreChamp = new CadreChamp();
                _champ.Parent = _cadreChamp;
                _champ.SetBounds(0, 0, place.Width, place.Height);
                _cadreChamp.Bounds = RectangleToScreen(place);
                _cadreChamp.Show(FindForm());
                _cadreChamp.Bounds = RectangleToScreen(place); // affichée, elle n'a plus de hauteur minimale
            }
            else
            {
                _champ.Parent = this;
                _champ.Bounds = place;
            }

            _finChamp = fin;
            _champ.Visible = true;
            _champ.BringToFront();
            _champ.Focus();
            _champ.SelectAll();
        }

        private void FinirChamp(bool garder)
        {
            Action<string> fin = _finChamp;
            if (fin == null) return;
            _finChamp = null;
            string texte = _champ.Text.Trim();
            _champ.Visible = false;
            _champ.Font = null; // la nôtre peut être libérée au prochain changement de taille
            if (_cadreChamp != null && _cadreChamp.Visible)
            {
                bool ici = Form.ActiveForm == _cadreChamp;
                _cadreChamp.Hide();
                if (ici && FindForm() != null) FindForm().Activate(); // sauf si l'utilisateur est déjà parti dans une autre appli
            }

            if (garder && texte.Length > 0) fin(texte);
            Focus();
            Invalidate();
        }

        // --- animation -------------------------------------------------------------------

        public void Reveiller()
        {
            if (_animation.Enabled) return;
            _avant = DateTime.UtcNow;
            _animation.Start();
        }

        private void Avancer()
        {
            DateTime m = DateTime.UtcNow;
            float dt = Math.Min(0.06f, (float)(m - _avant).TotalSeconds);
            _avant = m;
            bool bouge = false;
            foreach (Element e in Tous())
            {
                float vise = e == _survole && e.Actif && e.Cliquable ? 1 : 0;
                if (Math.Abs(e.Survol - vise) > 0.001f)
                {
                    e.Survol = vise > e.Survol ? Math.Min(vise, e.Survol + dt / 0.12f) : Math.Max(vise, e.Survol - dt / 0.12f);
                    Invalider(e);
                    bouge = true;
                }

                if (e.Visible && e.Animer(dt))
                {
                    Invalider(e);
                    bouge = true;
                }
            }

            if (_page != null && Math.Abs(_page.Defilement - _cible) > 0.5f)
            {
                _page.Defilement += (_cible - _page.Defilement) * Math.Min(1, dt * 16);
                if (Math.Abs(_page.Defilement - _cible) <= 0.5f) _page.Defilement = _cible;
                Rafraichir();
                bouge = true;
            }

            if (!bouge) _animation.Stop();
        }

        private IEnumerable<Element> Tous()
        {
            IEnumerable<Element> t = _fixes;
            if (_page != null) t = t.Concat(_page.Elements);
            if (_dialogue != null) t = t.Concat(_dialogue.Elements);
            return t.ToList();
        }

        // --- souris ------------------------------------------------------------------------

        private Element Sous(Point p)
        {
            Element b = Chercher(_fixes, p);
            if (b is BoutonFenetre) return b; // même quand un dialogue est ouvert
            if (_dialogue != null) return Chercher(_dialogue.Elements, p);
            Element e = b;
            if (e != null) return e;
            return _page != null && p.Y >= HautPage - D(14) ? Chercher(_page.Elements, p) : null;
        }

        private Element Chercher(List<Element> liste, Point p)
        {
            for (int i = liste.Count - 1; i >= 0; i--)
            {
                Element e = liste[i];
                if (e.Visible && (e.Cliquable || e.Bulle != null) && ZoneEcran(e).Contains(p)) return e;
            }

            return null;
        }

        private PointF Local(Element e, Point p)
        {
            PointF o = Origine(e);
            return new PointF(p.X - o.X, p.Y - o.Y);
        }

        /// <summary>Vrai là où la fenêtre se déplace : dans la barre du haut et autour, sauf sur ce qui se clique.</summary>
        public bool PourDeplacer(Point p)
        {
            return SansCadre && _choix == null && p.Y >= 0 && p.Y < D(Bandeau.Haut + Bandeau.Epaisseur + 4) && Sous(p) == null
                && (_dialogue == null || !_dialogue.Cadre.Contains(p));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84 && SansCadre) // WM_NCHITTEST : on laisse la fenêtre répondre pour sa barre et son bord du haut
            {
                long l = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF)));
                if (p.Y < BordHaut || PourDeplacer(p))
                {
                    m.Result = new IntPtr(-1); // HTTRANSPARENT
                    return;
                }
            }

            base.WndProc(ref m);
        }

        /// <summary>Épaisseur du bord du haut qui redimensionne la fenêtre. Zéro quand elle est agrandie.</summary>
        public int BordHaut;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Sons.Eveiller();
            if (_choix != null)
            {
                int s = -1;
                for (int i = 0; i < _choix.Length; i++) if (LigneChoix(i).Contains(e.Location)) s = i;
                if (s != _choixSurvole)
                {
                    _choixSurvole = s;
                    Invalidate(Rectangle.Ceiling(RectangleF.Inflate(_zoneChoix, D(4), D(4))));
                }

                Cursor = s >= 0 ? Cursors.Hand : Cursors.Default;
                return;
            }

            if (_prise >= 0 && _page != null)
            {
                float course = Height - HautPage - D(12) - Poignee.Height;
                _page.Defilement = _cible = Courbes.Borner((e.Y - _prise - HautPage) / Math.Max(1, course), 0, 1) * DefilementMax;
                Rafraichir();
                return;
            }

            if (_presse != null)
            {
                _presse.Deplacer(Local(_presse, e.Location), true);
                return;
            }

            Element dessous = Sous(e.Location);
            if (dessous != _survole)
            {
                if (_survole != null) _survole.Sortir();
                _survole = dessous;
                if (_bulle) Invalidate();
                _bulle = false;
                _attenteBulle.Stop();
                if (dessous != null && dessous.Bulle != null) _attenteBulle.Start();
                Reveiller();
            }

            if (dessous != null) dessous.Deplacer(Local(dessous, e.Location), false);
            Cursor = dessous != null && dessous.Cliquable && dessous.Actif ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_survole != null) _survole.Sortir();
            _survole = null;
            _attenteBulle.Stop();
            if (_bulle) Invalidate();
            _bulle = false;
            Reveiller();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (_clavier)
            {
                _clavier = false;
                Invalidate();
            }

            if (_bulle)
            {
                _bulle = false;
                Invalidate();
            }

            _attenteBulle.Stop();
            if (e.Button != MouseButtons.Left) return;
            if (_choix != null)
            {
                int i = -1;
                for (int k = 0; k < _choix.Length; k++) if (LigneChoix(k).Contains(e.Location)) i = k;
                Choisir(i);
                return;
            }

            RectangleF p = Poignee;
            if (_dialogue == null && !p.IsEmpty && e.X >= p.X - D(6) && e.Y >= HautPage)
            {
                if (!p.Contains(p.X + 1, e.Y)) _cible = Courbes.Borner(_page.Defilement + (e.Y < p.Y ? -1 : 1) * (Height - HautPage) * 0.8f, 0, DefilementMax);
                else _prise = e.Y - p.Y;
                Reveiller();
                Invalidate();
                return;
            }

            Element dessous = Sous(e.Location);
            if (dessous == null || !dessous.Actif || !dessous.Cliquable) return;
            _presse = dessous;
            _focus = dessous;
            dessous.Enfonce = true;
            dessous.Presser(Local(dessous, e.Location));
            Invalider(dessous);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_prise >= 0)
            {
                _prise = -1;
                Invalidate();
                return;
            }

            Element p = _presse;
            if (p == null) return;
            _presse = null;
            p.Enfonce = false;
            Invalider(p);
            p.Relacher(Local(p, e.Location));
            if (e.Button == MouseButtons.Left && p.Actif && p.Visible && ZoneEcran(p).Contains(e.Location)) p.Activer();
            OnMouseMove(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_dialogue != null) return;
            FermerChoix();
            FinirChamp(true);
            float max = DefilementMax;
            if (max <= 0) return;
            _cible = Courbes.Borner(_cible - e.Delta / 120f * D(90), 0, max);
            Reveiller();
        }

        // --- clavier -------------------------------------------------------------------------

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.PageDown: case Keys.PageUp: case Keys.Home: case Keys.End:
                case Keys.Enter: case Keys.Escape:
                    return true;
            }

            return base.IsInputKey(k);
        }

        protected override bool ProcessDialogKey(Keys k)
        {
            if ((k & Keys.KeyCode) == Keys.Tab && (k & (Keys.Control | Keys.Alt)) == 0 && !_champ.Visible)
            {
                Suivant((k & Keys.Shift) != 0 ? -1 : 1);
                return true;
            }

            return base.ProcessDialogKey(k);
        }

        private List<Element> Atteignables()
        {
            IEnumerable<Element> t = _dialogue != null ? _dialogue.Elements : _fixes.Where(e => !(e is BoutonFenetre)).Concat(_page == null ? new List<Element>() : _page.Elements).Concat(_fixes.Where(e => e is BoutonFenetre));
            return t.Where(e => e.Visible && e.Actif && e.Cliquable).ToList();
        }

        private void Suivant(int sens)
        {
            FermerChoix();
            List<Element> l = Atteignables();
            if (l.Count == 0) return;
            int i = _focus == null ? (sens > 0 ? -1 : 0) : l.IndexOf(_focus);
            _focus = l[((i + sens) % l.Count + l.Count) % l.Count];
            _clavier = true;
            Devoiler(_focus);
            AccessibilityNotifyClients(AccessibleEvents.Focus, Exposes().IndexOf(_focus));
            Invalidate();
        }

        private void Devoiler(Element e)
        {
            if (_dialogue != null || _fixes.Contains(e) || _page == null) return;
            float visible = Height - HautPage;
            if (e.Zone.Top - D(20) < _cible) _cible = e.Zone.Top - D(20);
            else if (e.Zone.Bottom + D(20) > _cible + visible) _cible = e.Zone.Bottom + D(20) - visible;
            _cible = Courbes.Borner(_cible, 0, DefilementMax);
            Reveiller();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Keys k = e.KeyCode;
            if (_choix != null)
            {
                if (k == Keys.Down) _choixSurvole = (_choixSurvole + 1) % _choix.Length;
                else if (k == Keys.Up) _choixSurvole = (_choixSurvole + _choix.Length - 1 + (_choixSurvole < 0 ? 1 : 0)) % _choix.Length;
                else if (k == Keys.Enter || k == Keys.Space) { Choisir(_choixSurvole); return; }
                else if (k == Keys.Escape) { FermerChoix(); return; }
                Invalidate();
                e.Handled = true;
                return;
            }

            if (k == Keys.Escape && _dialogue != null)
            {
                _dialogue.Annuler();
                e.Handled = true;
                return;
            }

            if (_focus != null && _clavier && _focus.Actif && _focus.Visible)
            {
                Element vise = _focus; // changer la langue ou le type de PC refait les pages : _focus peut disparaître
                if (vise.Touche(k))
                {
                    if (_focus == vise) Invalider(vise);
                    e.Handled = true;
                    return;
                }

                if (k == Keys.Space || k == Keys.Enter)
                {
                    _focus.Activer();
                    e.Handled = true;
                    return;
                }
            }

            float pas = k == Keys.PageDown ? Height * 0.7f : k == Keys.PageUp ? -Height * 0.7f : k == Keys.Down ? D(60) : k == Keys.Up ? -D(60) : 0;
            if (pas == 0 || _dialogue != null) return;
            _cible = Courbes.Borner(_cible + pas, 0, DefilementMax);
            Reveiller();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (_clavier) Invalidate();
        }

        // --- lecteurs d'écran -------------------------------------------------------------------

        internal List<Element> Exposes()
        {
            IEnumerable<Element> t = _dialogue != null ? _dialogue.Elements : _fixes.Concat(_page == null ? new List<Element>() : _page.Elements);
            return t.Where(e => e.Visible && !string.IsNullOrEmpty(e.Nom)).ToList();
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new Lecteur(this);
        }

        private sealed class Lecteur : ControlAccessibleObject
        {
            private readonly Scene _s;

            public Lecteur(Scene s) : base(s)
            {
                _s = s;
            }

            public override int GetChildCount()
            {
                return _s.Exposes().Count;
            }

            public override AccessibleObject GetChild(int i)
            {
                List<Element> l = _s.Exposes();
                return i >= 0 && i < l.Count ? new LecteurElement(this, _s, l[i]) : null;
            }

            public override AccessibleObject GetFocused()
            {
                return _s._focus == null ? this : (AccessibleObject)new LecteurElement(this, _s, _s._focus);
            }

            public override AccessibleObject HitTest(int x, int y)
            {
                Point p = _s.PointToClient(new Point(x, y));
                Element e = _s.Exposes().LastOrDefault(z => _s.ZoneEcran(z).Contains(p));
                return e == null ? this : (AccessibleObject)new LecteurElement(this, _s, e);
            }
        }

        private sealed class LecteurElement : AccessibleObject
        {
            private readonly AccessibleObject _parent;
            private readonly Scene _s;
            private readonly Element _e;

            public LecteurElement(AccessibleObject parent, Scene s, Element e)
            {
                _parent = parent;
                _s = s;
                _e = e;
            }

            public override AccessibleObject Parent { get { return _parent; } }
            public override string Name { get { return _e.Nom; } set { } }
            public override string Description { get { return _e.Bulle ?? _e.Aide; } }
            public override string Value { get { return _e.Valeur; } set { } }
            public override AccessibleRole Role { get { return _e.Role; } }
            public override string DefaultAction { get { return _e.Cliquable ? Langue.T("Appuyer") : null; } }
            public override Rectangle Bounds { get { return _s.RectangleToScreen(Rectangle.Round(_s.ZoneEcran(_e))); } }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates e = AccessibleStates.None;
                    if (_e.Cliquable) e |= AccessibleStates.Focusable;
                    if (_s._focus == _e) e |= AccessibleStates.Focused;
                    if (_e.Coche) e |= AccessibleStates.Checked;
                    if (!_e.Actif) e |= AccessibleStates.Unavailable;
                    return e;
                }
            }

            public override void DoDefaultAction()
            {
                if (_e.Cliquable && _e.Actif) _e.Activer();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animation.Dispose();
                _attenteBulle.Dispose();
                _finAvis.Dispose();
                _finTaille.Dispose();
                _fumees.Dispose();
                if (_cadreChamp != null) _cadreChamp.Dispose();
                _fond.Dispose();
                if (_decor != null) _decor.Dispose();
                if (_toile != null) _toile.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Petite fenêtre pleine qui porte le champ de texte quand la fenêtre principale est transparente.</summary>
    internal sealed class CadreChamp : Form
    {
        public CadreChamp()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Hex(0x2A2D37);
            MinimumSize = new Size(1, 1);
        }
    }
}
