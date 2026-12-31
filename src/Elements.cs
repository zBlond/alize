using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Alize
{
    /// <summary>Un texte. Change de contenu sans tout redessiner.</summary>
    internal sealed class Libelle : Element
    {
        private string _texte = "";
        public int Taille;
        public int Graisse;
        public Func<Color> Couleur = () => Theme.Texte;
        public StringAlignment Horizontal = StringAlignment.Near;
        public StringAlignment Vertical = StringAlignment.Center;
        public bool Lignes;

        public Libelle(string texte, int taille, int graisse)
        {
            Taille = taille;
            Graisse = graisse;
            Texte = texte;
        }

        /// <summary>Texte secondaire : blanc à 75 %.</summary>
        public static Libelle Second(string texte, int taille = 15)
        {
            return new Libelle(texte, taille, 400) { Couleur = () => Theme.Secondaire };
        }

        /// <summary>Titre de carte.</summary>
        public static Libelle Titre(string texte)
        {
            return new Libelle(texte, 17, 600);
        }

        public string Texte
        {
            get { return _texte; }
            set
            {
                value = value ?? "";
                if (_texte == value) return;
                _texte = value;
                Nom = value;
                Redessiner();
            }
        }

        public float Largeur { get { return Metre.Largeur(_texte, Police.De(Taille, Graisse)) + 2; } }

        public float HauteurPour(float largeur)
        {
            return Metre.Hauteur(_texte, Police.De(Taille, Graisse), largeur) + 1;
        }

        public override void Dessiner(Graphics g)
        {
            Peindre.Texte(g, _texte, Police.De(Taille, Graisse), Couleur(), Zone, Horizontal, Lignes ? StringAlignment.Near : Vertical, Lignes);
        }
    }

    internal enum Genre { Vif, Verre, Choisi }

    /// <summary>Bouton en relief. 38 de haut pour l'action de la page, 34 pour les autres, 32 sur une ligne de titre, 28 pour une pastille.</summary>
    internal sealed class Bouton : Element
    {
        private string _texte;
        private Genre _genre;
        public readonly int Haut;
        public bool Fleche;
        public bool Gauche; // texte à gauche, pour les noms d'une liste
        public bool Exclusif; // une pastille parmi d'autres : déjà choisie, elle ne fait rien
        public Action Clic;

        public Bouton(string texte, Genre genre, int haut, Action clic)
        {
            _texte = Nom = texte;
            _genre = genre;
            Haut = haut;
            Clic = clic;
            Role = AccessibleRole.PushButton;
        }

        public override bool Cliquable { get { return true; } }
        public override bool Coche { get { return _genre == Genre.Choisi; } }

        public string Texte
        {
            get { return _texte; }
            set
            {
                if (_texte == value) return;
                _texte = Nom = value;
                Redessiner();
            }
        }

        public Genre Genre
        {
            get { return _genre; }
            set
            {
                if (_genre == value) return;
                _genre = value;
                Redessiner();
            }
        }

        private int Taille { get { return Haut <= 28 ? 13 : 15; } }

        public float Largeur
        {
            get { return (float)Math.Ceiling(Metre.Largeur(_texte, Police.De(Taille, 600))) + D(0.8f * Haut) + (Fleche ? D(16) : 0); }
        }

        /// <summary>Place le bouton d'après son bord droit.</summary>
        public float ADroite(float droite, float y)
        {
            Zone = new RectangleF(droite - Largeur, y, Largeur, D(Haut));
            return Zone.Left;
        }

        public float AGauche(float gauche, float y)
        {
            Zone = new RectangleF(gauche, y, Largeur, D(Haut));
            return Zone.Right;
        }

        public override void Dessiner(Graphics g)
        {
            Color encre;
            if (!Actif)
            {
                Relief.Plat(g, Zone, Zone.Height / 2);
                encre = Encre(Theme.SurBouton);
            }
            else
            {
                if (_genre == Genre.Vif) Relief.Principal(g, Zone, Zone.Height / 2, Survol, Enfonce);
                else if (_genre == Genre.Choisi) Relief.Choisi(g, Zone, Zone.Height / 2, Survol, Enfonce);
                else Relief.Bouton(g, Zone, Zone.Height / 2, Relief.Vitre, false, Survol, Enfonce);
                encre = _genre == Genre.Verre ? Theme.SurBouton : Theme.Texte;
            }

            RectangleF t = Zone;
            if (Enfonce && Actif) t.Y += Math.Max(1, D(1));
            if (Fleche)
            {
                Peindre.Chevron(g, t.Right - D(17), t.Y + t.Height / 2, encre);
                t = new RectangleF(t.X + D(16), t.Y, t.Width - D(42), t.Height);
            }

            else if (Gauche) t = new RectangleF(t.X + D(16), t.Y, t.Width - D(32), t.Height);

            Peindre.Texte(g, _texte, Police.De(Taille, 600), encre, t, Fleche || Gauche ? StringAlignment.Near : StringAlignment.Center);
        }

        public override void Activer()
        {
            if (Exclusif && _genre == Genre.Choisi) return;
            Sons.Jouer(Exclusif ? Son.Bascule : Son.Clic);
            if (Clic != null) Clic();
        }
    }

    /// <summary>Barre de verre en relief, avec une pastille teintée qui glisse sur le choix. Chaque case suit la largeur de son texte.</summary>
    internal sealed class Segments : Element
    {
        private string[] _noms;
        private int _choisi;
        private float _position;
        private int _survole = -1;
        public Action<int> Change;

        public Segments(params string[] noms)
        {
            _noms = noms;
            Role = AccessibleRole.PageTabList;
            Nom = noms.Length > 0 ? noms[0] : "";
        }

        public override bool Cliquable { get { return true; } }

        public string[] Noms
        {
            get { return _noms; }
            set
            {
                if (_noms.SequenceEqual(value)) return;
                _noms = value;
                if (_choisi >= value.Length) _choisi = 0;
                _position = _choisi;
                Redessiner();
            }
        }

        public int Choisi
        {
            get { return _choisi; }
            set
            {
                if (value == _choisi || value < 0 || value >= _noms.Length) return;
                _choisi = value;
                Nom = _noms[value];
                Redessiner();
                if (Scene != null) Scene.Reveiller();
            }
        }

        /// <summary>Largeur de la barre, avec cette marge autour de chaque texte.</summary>
        public float LargeurIdeale(int marge = 30)
        {
            return Mots.Sum() + _noms.Length * D(marge) + D(8);
        }

        private float[] _mots;   // largeur de chaque texte
        private string[] _mesures;
        private float _facteur;

        private float[] Mots
        {
            get
            {
                if (_mots != null && _mesures == _noms && _facteur == Echelle.Facteur) return _mots;
                Font f = Police.De(15, 600);
                _mesures = _noms;
                _facteur = Echelle.Facteur;
                return _mots = _noms.Select(n => (float)Math.Ceiling(Metre.Largeur(n, f))).ToArray();
            }
        }

        /// <summary>Place d'une case. Entre deux cases, la pastille passe de la largeur de l'une à celle de l'autre.</summary>
        private RectangleF Case(float i)
        {
            float m = D(4), marge = (Zone.Width - 2 * m - Mots.Sum()) / _noms.Length;
            int a = Math.Max(0, Math.Min(_noms.Length - 1, (int)i)), b = Math.Min(_noms.Length - 1, a + 1);
            float x = Zone.X + m, reste = i - a;
            for (int k = 0; k < a; k++) x += Mots[k] + marge;
            float l = Mots[a] + marge, suivante = Mots[b] + marge;
            return new RectangleF(x + reste * l, Zone.Y + m, l + reste * (suivante - l), Zone.Height - 2 * m);
        }

        public override bool Animer(float dt)
        {
            float ecart = _choisi - _position;
            if (Math.Abs(ecart) < 0.004f)
            {
                bool fini = _position == _choisi;
                _position = _choisi;
                return !fini;
            }

            _position += ecart * Math.Min(1, dt * 18);
            return true;
        }

        public override void Dessiner(Graphics g)
        {
            if (Actif) Relief.Bouton(g, Zone, Zone.Height / 2, Relief.Vitre, false, 0, false);
            else Relief.Plat(g, Zone, Zone.Height / 2);

            RectangleF p = Case(_position);
            if (Actif) Relief.Choisi(g, p, p.Height / 2, 0, false);
            else Relief.Plat(g, p, p.Height / 2);

            for (int i = 0; i < _noms.Length; i++)
            {
                RectangleF r = Case(i);
                if (Actif && i == _survole && i != _choisi) Peindre.Remplir(g, r, r.Height / 2, Color.FromArgb((int)(22 * Survol), 255, 255, 255));
                Color encre = !Actif ? Encre(Theme.SurBouton) : i == _choisi ? Theme.Texte : Theme.SurBouton;
                Peindre.Texte(g, _noms[i], Police.De(15, 600), encre, r, StringAlignment.Center);
            }
        }

        private int Sous(PointF p)
        {
            for (int i = 0; i < _noms.Length; i++) if (Case(i).Contains(p)) return i;
            return -1;
        }

        public override void Deplacer(PointF p, bool appuye)
        {
            int s = Sous(p);
            if (s == _survole) return;
            _survole = s;
            Redessiner();
        }

        public override void Sortir()
        {
            _survole = -1;
            Redessiner();
        }

        public override void Relacher(PointF p)
        {
            int s = Sous(p);
            if (s >= 0) Prendre(s);
        }

        private void Prendre(int s)
        {
            if (s == _choisi || Change == null) return;
            Sons.Jouer(Son.Clic);
            Change(s);
        }

        public override bool Touche(Keys k)
        {
            int vise = k == Keys.Right ? _choisi + 1 : k == Keys.Left ? _choisi - 1 : _choisi;
            if (vise == _choisi) return k == Keys.Right || k == Keys.Left || k == Keys.Enter || k == Keys.Space;
            if (vise >= 0 && vise < _noms.Length) Prendre(vise);
            return true;
        }
    }

    /// <summary>Réglage oui ou non : l'interrupteur de 40 sur 22 à gauche, son texte à côté. Toute la ligne se clique.</summary>
    internal sealed class Interrupteur : Element
    {
        private bool _oui;
        private float _position;
        private readonly string _texte;
        public Action<bool> Change;

        /// <summary>Place prise par l'interrupteur et son texte.</summary>
        public float LargeurTexte { get { return D(54) + (float)Math.Ceiling(Metre.Largeur(_texte, Police.De(15, 500))) + D(2); } }

        public const int Ligne = 40, Pas = 44; // hauteur d'une ligne, et d'une ligne à la suivante

        public Interrupteur(string texte, string aide, Action<bool> change)
        {
            _texte = Nom = texte;
            Aide = aide;
            Change = change;
            Role = AccessibleRole.CheckButton;
        }

        public override bool Cliquable { get { return true; } }
        public override bool Coche { get { return _oui; } }

        public bool Oui
        {
            get { return _oui; }
            set
            {
                if (_oui == value) return;
                _oui = value;
                Redessiner();
                if (Scene != null) Scene.Reveiller();
            }
        }

        public void Poser(bool oui)
        {
            _oui = oui;
            _position = oui ? 1 : 0;
            Redessiner();
        }

        public override bool Animer(float dt)
        {
            float vise = _oui ? 1 : 0;
            if (_position == vise) return false;
            _position = vise > _position ? Math.Min(vise, _position + dt / 0.13f) : Math.Max(vise, _position - dt / 0.13f);
            return true;
        }

        public override void Dessiner(Graphics g)
        {
            if (_texte.Length > 0)
                Peindre.Texte(g, _texte, Police.De(15, 500), Encre(Theme.Texte), new RectangleF(Zone.X + D(54), Zone.Y, Zone.Width - D(54), Zone.Height));

            var r = new RectangleF(Zone.X, Zone.Y + (Zone.Height - D(22)) / 2, D(40), D(22));
            if (!Actif)
            {
                Relief.Plat(g, r, r.Height / 2);
            }
            else
            {
                bool plein = _position > 0.5f;
                Relief.Bouton(g, r, r.Height / 2, plein ? Theme.Vif : Color.FromArgb(40, 255, 255, 255), plein, Survol, false);
            }

            float t = _position * _position * (3 - 2 * _position), d = D(18);
            var bille = new RectangleF(r.X + D(2) + t * (r.Width - d - D(4)), r.Y + D(2), d, d);
            if (Actif) Relief.Bouton(g, bille, d / 2, Theme.Ivoire, true, 0, false);
            else Peindre.Remplir(g, bille, d / 2, Color.FromArgb(90, 255, 255, 255));
        }

        public override void Activer()
        {
            Oui = !_oui;
            Sons.Jouer(Son.Bascule);
            if (Change != null) Change(_oui);
        }
    }

    /// <summary>Valeur que l'on fait glisser.</summary>
    internal sealed class Reglette : Element
    {
        public const int Largeur = 220, Haut = 34, HautNom = 60; // 24 de verre dans 34 à cliquer, avec ou sans le nom au-dessus
        private const int Verre = 24, Bord = 3, Rond = 18;
        private readonly string _texte, _unite;
        private readonly int _min, _max, _pas;
        private readonly bool _nomme;
        private int _valeur;
        private bool _saisie;
        public Action<int> Change;

        /// <summary>Avec nomme, le nom s'écrit sur la ligne au-dessus de la barre.</summary>
        public Reglette(string texte, int min, int max, int pas, string unite, string aide, Action<int> change, bool nomme = true)
        {
            _texte = Nom = texte;
            _min = min;
            _max = max;
            _pas = pas;
            _unite = unite;
            _nomme = nomme;
            Aide = aide;
            Change = change;
            Role = AccessibleRole.Slider;
        }

        public override bool Cliquable { get { return true; } }
        public override string Valeur { get { return _valeur + _unite; } }

        public int Nombre
        {
            get { return _valeur; }
            set
            {
                value = Math.Max(_min, Math.Min(_max, value));
                if (value == _valeur) return;
                _valeur = value;
                Redessiner();
            }
        }

        private RectangleF Barre
        {
            get { return new RectangleF(Zone.X, Zone.Bottom - D(Haut) + D(5), Math.Min(Zone.Width, D(Largeur)), D(Verre)); }
        }

        public override void Dessiner(Graphics g)
        {
            if (_nomme) Peindre.Texte(g, _texte, Police.De(15, 500), Encre(Theme.Texte), new RectangleF(Zone.X, Zone.Y, Zone.Width, D(22)));

            RectangleF b = Barre;
            float t = (_valeur - _min) / (float)(_max - _min), bord = D(Bord), rond = D(Rond);
            var plein = new RectangleF(b.X + bord, b.Y + bord, rond + (b.Width - 2 * bord - rond) * t, b.Height - 2 * bord);
            Font f = Police.De(13, 600);
            float droite = b.Right - D(20), l = Peindre.Largeur(g, _valeur + _unite, f), prise = plein.Right - D(7);
            if (Actif)
            {
                Relief.Bouton(g, b, b.Height / 2, Relief.Vitre, false, Survol, false);
                Relief.Choisi(g, plein, plein.Height / 2, 0, false);
                // Derrière le nombre, le repère le rendrait illisible : il s'efface.
                if (prise < droite - l - D(4) || prise > droite + D(4))
                    Peindre.Remplir(g, new RectangleF(prise - D(1.5f), b.Y + b.Height / 2 - D(5), D(3), D(10)), D(1.5f), Theme.Ivoire);
            }
            else
            {
                Relief.Plat(g, b, b.Height / 2);
                Peindre.Remplir(g, plein, plein.Height / 2, Color.FromArgb(28, 255, 255, 255));
            }

            Peindre.Texte(g, _valeur + _unite, f, Encre(Theme.Texte), new RectangleF(droite - D(80), b.Y, D(80), b.Height), StringAlignment.Far);
        }

        private void Placer(PointF p)
        {
            RectangleF b = Barre;
            float bout = D(Bord) + D(Rond) / 2f, t = Courbes.Borner((p.X - b.X - bout) / Math.Max(1, b.Width - 2 * bout), 0, 1);
            Changer(_min + (int)Math.Round(t * (_max - _min) / _pas) * _pas);
        }

        private void Changer(int v)
        {
            int avant = _valeur;
            Nombre = v;
            if (avant != _valeur && Change != null) Change(_valeur);
        }

        public override void Presser(PointF p)
        {
            // Un clic sur le nom, au-dessus, ne doit pas changer la vitesse.
            RectangleF b = Barre;
            _saisie = p.Y >= b.Y - D(5) && p.X <= b.Right + D(5);
            if (_saisie) Placer(p);
        }

        public override void Deplacer(PointF p, bool appuye) { if (appuye && _saisie) Placer(p); }

        public override bool Touche(Keys k)
        {
            if (k == Keys.Right || k == Keys.Up) Changer(_valeur + _pas);
            else if (k == Keys.Left || k == Keys.Down) Changer(_valeur - _pas);
            else return k == Keys.Space || k == Keys.Enter;
            return true;
        }
    }

    /// <summary>Cinq ronds en colonne pour choisir la couleur vive.</summary>
    internal sealed class ChoixCouleur : Element
    {
        private int _survole = -1;
        public Action<int> Change;

        public ChoixCouleur()
        {
            Role = AccessibleRole.Slider;
            Nom = Langue.T("Couleur");
        }

        public override bool Cliquable { get { return true; } }
        public override string Valeur { get { return Langue.T(Theme.NomsCouleurs[Theme.Couleur]); } }

        private RectangleF Rond(int i)
        {
            float d = D(24), pas = (Zone.Height - d - D(12)) / 4;
            return new RectangleF(Zone.X + (Zone.Width - d) / 2, Zone.Y + D(6) + i * pas, d, d);
        }

        public override void Dessiner(Graphics g)
        {
            for (int i = 0; i < 5; i++)
            {
                RectangleF r = Rond(i);
                Relief.Bouton(g, r, r.Height / 2, Theme.CouleurVive(i), true, i == _survole ? Survol : 0, false);
                if (i == Theme.Couleur) Peindre.Contour(g, RectangleF.Inflate(r, D(4), D(4)), r.Height / 2 + D(4), Theme.Ivoire, Math.Max(2, D(2)));
            }
        }

        private int Sous(PointF p)
        {
            for (int i = 0; i < 5; i++) if (RectangleF.Inflate(Rond(i), D(6), D(6)).Contains(p)) return i;
            return -1;
        }

        public override void Deplacer(PointF p, bool appuye)
        {
            int s = Sous(p);
            if (s == _survole) return;
            _survole = s;
            Redessiner();
        }

        public override void Sortir() { _survole = -1; Redessiner(); }

        public override void Relacher(PointF p)
        {
            int s = Sous(p);
            if (s >= 0) Prendre(s);
        }

        private void Prendre(int s)
        {
            if (s == Theme.Couleur || Change == null) return;
            Sons.Jouer(Son.Clic);
            Change(s);
        }

        public override bool Touche(Keys k)
        {
            int v = Theme.Couleur + (k == Keys.Down || k == Keys.Right ? 1 : k == Keys.Up || k == Keys.Left ? -1 : 0);
            if (v >= 0 && v < 5) Prendre(v);
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Space || k == Keys.Enter;
        }
    }

    /// <summary>Petit écran avec quatre coins, pour placer l'affichage en jeu.</summary>
    internal sealed class ChoixCoin : Element
    {
        private static readonly string[] Coins = { "En haut à gauche", "En haut à droite", "En bas à gauche", "En bas à droite" };
        private int _coin = 1, _survole = -1;
        public Action<int> Change;

        public ChoixCoin()
        {
            Role = AccessibleRole.Slider;
            Nom = Langue.T("Coin de l'écran");
        }

        public override bool Cliquable { get { return true; } }
        public override string Valeur { get { return Langue.T(Coins[_coin]); } }

        public int Coin
        {
            get { return _coin; }
            set
            {
                _coin = value;
                Redessiner();
            }
        }

        public const int Largeur = 138, Hauteur = 80;

        private RectangleF Case(int i)
        {
            float w = D(38), h = D(13), m = D(8);
            RectangleF e = Zone;
            return new RectangleF(i % 2 == 0 ? e.X + m : e.Right - m - w, i < 2 ? e.Y + m : e.Bottom - m - h, w, h);
        }

        public override void Dessiner(Graphics g)
        {
            Relief.Plat(g, Zone, D(11));
            for (int i = 0; i < 4; i++)
            {
                RectangleF r = Case(i);
                if (!Actif) Relief.Plat(g, r, r.Height / 2);
                else if (i == _coin)
                {
                    // Comme le vrai affichage : trois mesures côte à côte.
                    Relief.Choisi(g, r, r.Height / 2, 0, false);
                    for (int k = -1; k <= 1; k++) Peindre.Remplir(g, new RectangleF(r.X + r.Width / 2 + D(9) * k - D(3), r.Y + r.Height / 2 - D(1.25f), D(6), D(2.5f)), D(1), Theme.Texte);
                }
                else Relief.Bouton(g, r, r.Height / 2, Relief.Vitre, false, i == _survole ? Survol : 0, false);
            }
        }

        private int Sous(PointF p)
        {
            RectangleF e = Zone;
            if (!e.Contains(p)) return -1;
            return (p.X > e.X + e.Width / 2 ? 1 : 0) + (p.Y > e.Y + e.Height / 2 ? 2 : 0);
        }

        public override void Deplacer(PointF p, bool appuye)
        {
            int s = Sous(p);
            if (s == _survole) return;
            _survole = s;
            Redessiner();
        }

        public override void Sortir() { _survole = -1; Redessiner(); }

        public override void Relacher(PointF p)
        {
            int s = Sous(p);
            if (s >= 0) Prendre(s);
        }

        private void Prendre(int s)
        {
            if (s == _coin) return;
            Sons.Jouer(Son.Clic);
            Coin = s;
            if (Change != null) Change(s);
        }

        public override bool Touche(Keys k)
        {
            if (k == Keys.Left) Prendre(_coin & 2);
            else if (k == Keys.Right) Prendre(_coin | 1);
            else if (k == Keys.Up) Prendre(_coin & 1);
            else if (k == Keys.Down) Prendre(_coin | 2);
            else return k == Keys.Space || k == Keys.Enter;
            return true;
        }
    }

    /// <summary>Fine barre d'avancement ou de remplissage.</summary>
    internal sealed class Barre : Element
    {
        private float _part;
        public Func<Color> Couleur = () => Theme.Vif;

        public Barre()
        {
            Role = AccessibleRole.ProgressBar;
        }

        public float Part
        {
            get { return _part; }
            set
            {
                value = Courbes.Borner(value, 0, 1);
                if (Math.Abs(value - _part) < 0.002f) return;
                _part = value;
                Redessiner();
            }
        }

        public override void Dessiner(Graphics g)
        {
            Tracer(g, Zone, _part, Couleur());
        }

        public static void Tracer(Graphics g, RectangleF r, float part, Color c)
        {
            // Une jauge est plate : le relief est réservé à ce qui se clique.
            Peindre.Remplir(g, r, r.Height / 2, Color.FromArgb(24, 255, 255, 255));
            if (part <= 0) return;
            r.Width = Math.Max(r.Height, r.Width * part);
            Peindre.Remplir(g, r, r.Height / 2, c);
        }
    }

    /// <summary>Les deux dernières minutes d'une température.</summary>
    internal sealed class MiniGraphe : Element
    {
        private float[] _valeurs = new float[0];
        public Func<Color> Couleur = () => Theme.Vif;

        public void Montrer(float[] valeurs)
        {
            _valeurs = valeurs;
            Redessiner();
        }

        public override void Dessiner(Graphics g)
        {
            if (_valeurs.Length < 2) return;
            float min = _valeurs.Min(), max = _valeurs.Max();
            float etendue = Math.Max(10, max - min), milieu = (min + max) / 2;
            float pas = Zone.Width / 119f, x0 = Zone.Right - pas * (_valeurs.Length - 1);
            PointF[] p = _valeurs.Select((v, i) => new PointF(x0 + i * pas, Zone.Y + Zone.Height / 2 - (v - milieu) / etendue * (Zone.Height - D(6)))).ToArray();
            Color c = Couleur();
            using (var aire = new GraphicsPath())
            {
                aire.AddLines(p);
                aire.AddLine(p[p.Length - 1].X, Zone.Bottom, p[0].X, Zone.Bottom);
                aire.CloseFigure();
                using (var b = new LinearGradientBrush(new RectangleF(Zone.X, Zone.Y - 1, Zone.Width, Zone.Height + 2), Theme.Alpha(c, 0.26f * c.A / 255f), Theme.Alpha(c, 0), 90f)) g.FillPath(b, aire);
            }

            using (var s = new Pen(c, D(2)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(s, p);
        }
    }

    /// <summary>Les ventilos en un coup d'œil : nom, vitesse, tours par minute.</summary>
    internal sealed class ListeVentilos : Element
    {
        public const int Ligne = 40;
        private List<VueVentilo> _vues = new List<VueVentilo>();

        public ListeVentilos()
        {
            Role = AccessibleRole.List;
        }

        public void Montrer(List<VueVentilo> vues)
        {
            _vues = vues;
            Nom = string.Join(". ", vues.Select(v => v.Nom + ", " + Francais.Tours(v.Tours) + (Souci(v) ?? "")).ToArray());
            Redessiner();
        }

        public int Nombre { get { return _vues.Count; } }

        private static string Souci(VueVentilo v)
        {
            return Langue.T(v.Etat == EtatVentilo.Arrete ? "À l'arrêt" : v.Etat == EtatVentilo.NeRepondPas ? "Ne répond pas" : v.Etat == EtatVentilo.Carte && !(v.Tours > 0) ? "Au repos" : null);
        }

        public override void Dessiner(Graphics g)
        {
            float h = D(Ligne), tours = D(104);
            // Les noms d'abord, tant que la barre garde un tiers de la place.
            float place = Zone.Width - tours, noms = _vues.Count == 0 ? 0 : _vues.Max(v => Peindre.Largeur(g, v.Nom, Police.De(15, 500))) + D(16);
            float barre = Zone.X + (float)Math.Round(Courbes.Borner(noms, place * 0.40f, place * 0.64f)), fin = Zone.Right - tours - D(14);
            if (_vues.All(v => !v.Pourcent.HasValue || Souci(v) != null)) barre = Zone.X + Math.Min(noms, place * 0.64f) - D(4); // aucune barre : l'état suit le nom, comme pour la batterie
            for (int i = 0; i < _vues.Count; i++)
            {
                VueVentilo v = _vues[i];
                float y = Zone.Y + i * h;
                bool arret = v.Etat == EtatVentilo.Arrete;
                Peindre.Texte(g, v.Nom, Police.De(15, 500), arret ? Theme.Alerte : Theme.Texte, new RectangleF(Zone.X, y, barre - Zone.X - D(12), h));
                string souci = Souci(v);
                if (souci != null)
                    Peindre.Texte(g, souci, Police.De(13, 400), arret ? Theme.Alerte : Theme.Secondaire, new RectangleF(barre, y, fin - barre, h));
                else if (v.Pourcent.HasValue)
                    Barre.Tracer(g, new RectangleF(barre, y + h / 2 - D(4), fin - barre, D(8)), v.Pourcent.Value / 100f, v.Etat == EtatVentilo.Regle ? Theme.Vif : Theme.Gris);
                Peindre.Texte(g, Francais.Tours(v.Tours), Police.De(15, 600), Theme.Texte, new RectangleF(Zone.Right - tours, y, tours, h), StringAlignment.Far);
            }
        }
    }

    /// <summary>Carte mère et disques : un nom, un détail, une température.</summary>
    internal sealed class ListeTemperatures : Element
    {
        internal sealed class Rang
        {
            public string Nom, Detail;
            public float? Temperature;
            public Famille Famille;
            public string Valeur;  // à la place d'une température
            public bool Alerte;
        }

        private List<Rang> _rangs = new List<Rang>();

        public ListeTemperatures()
        {
            Role = AccessibleRole.List;
        }

        public void Montrer(List<Rang> rangs)
        {
            _rangs = rangs;
            Nom = string.Join(". ", rangs.Select(r => r.Nom + " " + (r.Valeur ?? Francais.Degres(r.Temperature)) + (r.Detail.Length > 0 ? ", " + r.Detail : "")).ToArray());
            Redessiner();
        }

        public int Nombre { get { return _rangs.Count; } }

        public override void Dessiner(Graphics g)
        {
            float h = D(ListeVentilos.Ligne);
            for (int i = 0; i < _rangs.Count; i++)
            {
                Rang r = _rangs[i];
                float y = Zone.Y + i * h;
                float l = Zone.Width - D(58);
                float nom = Math.Min(l, Peindre.Largeur(g, r.Nom, Police.De(15, 500)) + 2);
                Peindre.Texte(g, r.Nom, Police.De(15, 500), Theme.Texte, new RectangleF(Zone.X, y, nom, h));
                if (r.Detail.Length > 0) Peindre.Texte(g, r.Detail, Police.De(13, 400), Theme.Secondaire, new RectangleF(Zone.X + nom + D(10), y, l - nom - D(10), h));
                Color couleur = r.Valeur == null ? Theme.PourTemperature(r.Temperature, r.Famille) : r.Alerte ? Theme.Alerte : Theme.Texte;
                Peindre.Texte(g, r.Valeur ?? Francais.Degres(r.Temperature), Police.De(15, 600), couleur, new RectangleF(Zone.Right - D(56), y, D(56), h), StringAlignment.Far);
            }
        }
    }

    /// <summary>Rend une ligne d'une liste cliquable : elle s'éclaire au survol, et un chevron suit son nom.</summary>
    internal sealed class LigneChoix : Element
    {
        private readonly string _texte;
        public Action Clic;

        public LigneChoix(string texte)
        {
            _texte = texte;
            Role = AccessibleRole.ButtonDropDown;
        }

        public override bool Cliquable { get { return true; } }

        public override void Dessiner(Graphics g)
        {
            RectangleF r = RectangleF.Inflate(Zone, D(10), -D(3));
            if (Survol > 0.01f) Peindre.Remplir(g, r, r.Height / 2, Theme.Alpha(Color.White, 0.08f * Survol));
            float x = Zone.X + Peindre.Largeur(g, _texte, Police.De(15, 500)) + D(14), y = Zone.Y + Zone.Height / 2;
            using (var p = new Pen(Theme.Secondaire, Math.Max(1.5f, D(1.8f))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(x - D(4), y - D(2)), new PointF(x, y + D(2)), new PointF(x + D(4), y - D(2)) });
        }

        public override void Activer() { Clic(); }
    }

    /// <summary>Courbe à cinq points : la température à l'horizontale, la vitesse à la verticale.</summary>
    internal sealed class EditeurCourbe : Element
    {
        private const float Tmin = 25, Tmax = 95;
        private List<PointCourbe> _points = Courbes.Assainir(null);
        private int _choisi = -1;
        private bool _tenu;
        private float? _temperature;
        public Action<List<PointCourbe>> Change;

        public EditeurCourbe()
        {
            Role = AccessibleRole.Chart;
            Nom = Langue.T("Courbe : vitesse des ventilos selon la température");
        }

        public override bool Cliquable { get { return true; } }

        public List<PointCourbe> Points
        {
            get { return _points; }
            set
            {
                if (_tenu) return; // la main sur un point : c'est elle qui commande
                _points = value.Select(p => new PointCourbe(p.T, p.P)).ToList();
                Redessiner();
            }
        }

        public float? Temperature
        {
            set
            {
                if (_temperature == value) return;
                _temperature = value;
                Redessiner();
            }
        }

        public override string Valeur
        {
            get { return string.Join(", ", _points.Select(p => Math.Round(p.T) + "° " + Math.Round(p.P) + " %").ToArray()); }
        }

        private RectangleF Cadre { get { return new RectangleF(Zone.X + D(46), Zone.Y + D(10), Zone.Width - D(54), Zone.Height - D(40)); } }

        private PointF Ecran(float t, float p)
        {
            RectangleF z = Cadre;
            return new PointF(z.X + (t - Tmin) / (Tmax - Tmin) * z.Width, z.Bottom - p / 100f * z.Height);
        }

        public override void Dessiner(Graphics g)
        {
            RectangleF z = Cadre;
            using (var s = new Pen(Theme.Trait, Math.Max(1, D(1))))
                foreach (int p in new[] { 0, 25, 50, 75, 100 })
                {
                    float y = (float)Math.Round(Ecran(Tmin, p).Y);
                    g.DrawLine(s, z.X, y, z.Right, y);
                    Peindre.Texte(g, p + Langue.T(" %"), Police.De(13, 400), Theme.Secondaire, new RectangleF(Zone.X, y - D(10), D(38), D(20)), StringAlignment.Far);
                }

            foreach (int t in new[] { 30, 40, 50, 60, 70, 80, 90 })
                Peindre.Texte(g, t + "°", Police.De(13, 400), Theme.Secondaire, new RectangleF(Ecran(t, 0).X - D(20), z.Bottom + D(8), D(40), D(20)), StringAlignment.Center);

            // Zone fermée : sous 30 %, un ventilo peut caler.
            RectangleF bas = RectangleF.FromLTRB(z.X, Ecran(Tmin, Courbes.Plancher).Y, z.Right, z.Bottom);
            Peindre.Remplir(g, bas, 0, Color.FromArgb(14, 255, 255, 255));

            var ligne = new List<PointF> { Ecran(Tmin, _points[0].P) };
            ligne.AddRange(_points.Select(p => Ecran(p.T, p.P)));
            ligne.Add(Ecran(Tmax, 100));
            Color vif = Actif ? Theme.Vif : Theme.Gris;
            using (var aire = new GraphicsPath())
            {
                aire.AddLines(ligne.ToArray());
                aire.AddLine(z.Right, z.Bottom, z.X, z.Bottom);
                aire.CloseFigure();
                using (var b = new LinearGradientBrush(new RectangleF(z.X, z.Y - 1, z.Width, z.Height + 2), Theme.Alpha(vif, 0.22f), Theme.Alpha(vif, 0), 90f)) g.FillPath(b, aire);
            }

            using (var s = new Pen(vif, D(2.5f)) { LineJoin = LineJoin.Round }) g.DrawLines(s, ligne.ToArray());

            if (_temperature.HasValue && _temperature > Tmin && _temperature < Tmax)
            {
                PointF a = Ecran(_temperature.Value, Courbes.Interpoler(_points, _temperature.Value));
                using (var s = new Pen(Theme.Gris, D(1.4f)) { DashStyle = DashStyle.Dash }) g.DrawLine(s, a.X, z.Y, a.X, z.Bottom);
                bool gauche = a.X > z.Right - D(90);
                Peindre.Texte(g, Langue.T("Maintenant"), Police.De(13, 400), Theme.Secondaire, new RectangleF(gauche ? a.X - D(96) : a.X + D(8), z.Bottom - D(26), D(88), D(20)), gauche ? StringAlignment.Far : StringAlignment.Near);
            }

            if (!Actif) return;
            for (int i = 0; i < _points.Count; i++)
            {
                PointF p = Ecran(_points[i].T, _points[i].P);
                float r = D(i == _choisi ? 9 : 8);
                Relief.Bouton(g, new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r), r, Theme.Ivoire, true, 0, i == _choisi && _tenu);
            }

            if (_choisi < 0) return;
            PointCourbe c = _points[_choisi];
            PointF e = Ecran(c.T, c.P);
            string texte = Math.Round(c.T) + "°, " + Math.Round(c.P) + Langue.T(" %");
            float w = Peindre.Largeur(g, texte, Police.De(13, 600)) + D(22), h = D(28);
            float x = Math.Max(z.X, Math.Min(e.X - w / 2, z.Right - w)), yb = e.Y - h - D(14) < Zone.Y ? e.Y + D(14) : e.Y - h - D(14);
            var bulle = new RectangleF(x, yb, w, h);
            Relief.Dialogue(g, bulle, h / 2);
            Peindre.Texte(g, texte, Police.De(13, 600), Theme.Texte, bulle, StringAlignment.Center);
        }

        private void Bouger(int i, float t, float p)
        {
            float gauche = i == 0 ? Tmin : _points[i - 1].T + 2, droite = i == _points.Count - 1 ? 88 : _points[i + 1].T - 2;
            _points[i].T = Courbes.Borner(t, gauche, droite);
            _points[i].P = i == _points.Count - 1 ? 100 : Courbes.Borner(p, Courbes.Plancher, 100);

            // Les voisins suivent : la vitesse ne baisse jamais quand ça chauffe.
            for (int k = i + 1; k < _points.Count; k++) if (_points[k].P < _points[i].P) _points[k].P = _points[i].P;
            for (int k = i - 1; k >= 0; k--) if (_points[k].P > _points[i].P) _points[k].P = _points[i].P;
            Redessiner();
        }

        public override void Presser(PointF p)
        {
            _choisi = -1;
            float distance = D(24);
            for (int i = 0; i < _points.Count; i++)
            {
                PointF q = Ecran(_points[i].T, _points[i].P);
                var d = (float)Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
                if (d >= distance) continue;
                distance = d;
                _choisi = i;
            }

            _tenu = _choisi >= 0;
            Redessiner();
        }

        public override void Deplacer(PointF p, bool appuye)
        {
            if (!appuye || !_tenu) return;
            RectangleF z = Cadre;
            Bouger(_choisi, Tmin + (p.X - z.X) / z.Width * (Tmax - Tmin), (z.Bottom - p.Y) / z.Height * 100);
            Prevenir(); // tout de suite, sans attendre qu'on relâche
        }

        public override void Relacher(PointF p)
        {
            if (!_tenu) return;
            _tenu = false;
            Prevenir();
            Redessiner();
        }

        public override bool Touche(Keys k)
        {
            if (k == Keys.Space || k == Keys.Enter || k == Keys.PageDown || k == Keys.PageUp)
            {
                _choisi = (Math.Max(k == Keys.PageUp ? 0 : -1, _choisi) + (k == Keys.PageUp ? _points.Count - 1 : 1)) % _points.Count;
                Redessiner();
                return true;
            }

            if (_choisi < 0 || (k != Keys.Left && k != Keys.Right && k != Keys.Up && k != Keys.Down)) return false;
            PointCourbe c = _points[_choisi];
            Bouger(_choisi, c.T + (k == Keys.Right ? 1 : k == Keys.Left ? -1 : 0), c.P + (k == Keys.Up ? 1 : k == Keys.Down ? -1 : 0));
            Prevenir();
            return true;
        }

        private void Prevenir()
        {
            if (Change != null) Change(Courbes.Assainir(_points.Select(p => new PointCourbe(p.T, p.P)).ToList()));
        }
    }

    /// <summary>Températures sur une heure, un jour ou une semaine. Une seule courbe en couleur, les autres en gris.</summary>
    internal sealed class GrapheHistorique : Element
    {
        private float?[] _serie = new float?[0];
        private int _choisie;
        private DateTime _fin;
        private int _minutes = 60;
        private int _survol = -1;
        public static readonly string[] Noms = { "Processeur", "Carte graphique", "Carte mère", "Stockage" };

        public GrapheHistorique()
        {
            Role = AccessibleRole.Chart;
            Nom = Langue.T("Températures");
        }

        public override bool Cliquable { get { return false; } }

        /// <summary>Une seule courbe à la fois : celle qu'on a choisie, à sa propre échelle.</summary>
        public void Montrer(float?[][] series, int choisie, DateTime finUtc, int minutes)
        {
            _serie = choisie < series.Length ? series[choisie] : new float?[0];
            _choisie = choisie;
            _fin = finUtc;
            _minutes = minutes;
            Bulle = "";
            Redessiner();
        }

        public bool Vide
        {
            get { return _serie.Count(v => v.HasValue) < 2; }
        }

        private RectangleF Cadre { get { return new RectangleF(Zone.X + D(40), Zone.Y + D(8), Zone.Width - D(44), Zone.Height - D(36)); } }

        public override void Dessiner(Graphics g)
        {
            RectangleF z = Cadre;
            if (Vide)
            {
                Peindre.Texte(g, Langue.T("La courbe se dessine au fil des minutes. Laisse Alizé ouvert et reviens tout à l'heure."),
                    Police.De(15, 400), Theme.Secondaire, new RectangleF(Zone.X, Zone.Y, Zone.Width, Zone.Height), StringAlignment.Center, StringAlignment.Center, true);
                return;
            }

            float max = _serie.Max().Value, min = _serie.Min().Value;
            float haut = (float)Math.Ceiling((max + 3) / 10) * 10, bas = (float)Math.Floor((min - 3) / 10) * 10;
            if (haut - bas < 30) bas = haut - 30; // sinon, un demi-degré aurait l'air d'une montagne
            Func<float, float> y = v => z.Bottom - (v - bas) / (haut - bas) * z.Height;
            using (var s = new Pen(Theme.Trait, Math.Max(1, D(1))))
                for (float v = bas; v <= haut + 0.1f; v += haut - bas > 60 ? 20 : 10)
                {
                    float yy = (float)Math.Round(y(v));
                    g.DrawLine(s, z.X, yy, z.Right, yy);
                    Peindre.Texte(g, v + "°", Police.De(13, 400), Theme.Secondaire, new RectangleF(Zone.X, yy - D(10), D(32), D(20)), StringAlignment.Far);
                }

            DessinerHeures(g, z);
            Tracer(g, z, _serie, y, Theme.Vif, 2.6f);
            if (_survol >= 0) DessinerSurvol(g, z, y);
        }

        private float X(RectangleF z, int i)
        {
            return z.X + (i + 0.5f) / _serie.Length * z.Width;
        }

        private void Tracer(Graphics g, RectangleF z, float?[] s, Func<float, float> y, Color c, float epaisseur)
        {
            var bout = new List<PointF>();
            for (int i = 0; i <= s.Length; i++)
            {
                if (i < s.Length && s[i].HasValue)
                {
                    bout.Add(new PointF(X(z, i), y(s[i].Value)));
                    continue;
                }

                // Un trou dans les mesures (PC éteint) coupe la courbe : on n'invente rien.
                if (bout.Count > 1)
                {
                    using (var p = new GraphicsPath())
                    {
                        p.AddLines(bout.ToArray());
                        p.AddLine(bout[bout.Count - 1].X, z.Bottom, bout[0].X, z.Bottom);
                        p.CloseFigure();
                        using (var b = new LinearGradientBrush(new RectangleF(z.X, z.Y - 1, z.Width, z.Height + 2), Theme.Alpha(c, 0.24f), Theme.Alpha(c, 0), 90f)) g.FillPath(b, p);
                    }

                    using (var t = new Pen(c, D(epaisseur)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(t, bout.ToArray());
                }
                else if (bout.Count == 1)
                {
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, bout[0].X - D(2), bout[0].Y - D(2), D(4), D(4));
                }

                bout.Clear();
            }
        }

        private void DessinerHeures(Graphics g, RectangleF z)
        {
            DateTime fin = _fin.ToLocalTime(), debut = fin.AddMinutes(-_minutes);
            int pas = _minutes <= 60 ? 10 : _minutes <= 1440 ? 240 : 1440;
            DateTime t = debut.Date;
            while (t <= debut) t = t.AddMinutes(pas);
            for (; t < fin; t = t.AddMinutes(pas))
            {
                float x = z.X + (float)((t - debut).TotalMinutes / _minutes) * z.Width;
                string texte = _minutes <= 60 ? t.ToString("H:mm", Francais.Culture) : _minutes <= 1440 ? Francais.Heure(t.Hour) : t.ToString("ddd", Francais.Culture).TrimEnd('.');
                if (x < z.X + D(16) || x > z.Right - D(16)) continue;
                Peindre.Texte(g, texte, Police.De(13, 400), Theme.Secondaire, new RectangleF(x - D(30), z.Bottom + D(8), D(60), D(20)), StringAlignment.Center);
            }
        }

        private void DessinerSurvol(Graphics g, RectangleF z, Func<float, float> y)
        {
            if (_survol >= _serie.Length || !_serie[_survol].HasValue) return;
            float x = X(z, _survol);
            using (var s = new Pen(Theme.Gris, D(1.4f))) g.DrawLine(s, x, z.Y, x, z.Bottom);
            float v = _serie[_survol].Value, r = D(6);
            Peindre.Remplir(g, new RectangleF(x - r, y(v) - r, 2 * r, 2 * r), r, Theme.Texte); // un repère, pas un bouton

            DateTime t = _fin.ToLocalTime().AddMinutes(-_minutes + (_survol + 0.5) * _minutes / _serie.Length);
            string titre = _minutes <= 1440 ? t.ToString("H:mm", Francais.Culture) : Langue.F("{0} vers {1}", t.AddMinutes(30).ToString("dddd", Francais.Culture), Francais.Heure(t.AddMinutes(30).Hour));
            float w = D(196), h = D(56);
            float bx = x + D(14) + w > z.Right ? x - D(14) - w : x + D(14);
            var bulle = new RectangleF(bx, z.Y + D(6), w, h);
            Relief.Dialogue(g, bulle, D(12));
            Peindre.Texte(g, titre, Police.De(13, 600), Theme.Texte, new RectangleF(bulle.X + D(13), bulle.Y + D(6), w - D(26), D(22)));
            var l = new RectangleF(bulle.X + D(13), bulle.Y + D(28), w - D(26), D(22));
            Peindre.Texte(g, Langue.T(Noms[_choisie]), Police.De(13, 400), Theme.Secondaire, l);
            Peindre.Texte(g, Francais.Degres(v), Police.De(13, 600), Theme.Texte, l, StringAlignment.Far);
        }

        public override void Deplacer(PointF p, bool appuye)
        {
            if (Vide) return;
            RectangleF z = Cadre;
            int n = _serie.Length;
            int i = p.X < z.X || p.X > z.Right ? -1 : Math.Min(n - 1, (int)((p.X - z.X) / z.Width * n));

            // On accroche la mesure la plus proche, à deux colonnes près.
            if (i >= 0 && !_serie[i].HasValue)
                i = Enumerable.Range(Math.Max(0, i - 2), Math.Min(n, i + 3) - Math.Max(0, i - 2)).Where(k => _serie[k].HasValue)
                    .OrderBy(k => Math.Abs(k - i)).DefaultIfEmpty(-1).First();
            if (i == _survol) return;
            _survol = i;
            Redessiner();
        }

        public override void Sortir()
        {
            if (_survol < 0) return;
            _survol = -1;
            Redessiner();
        }
    }

    /// <summary>
    /// La barre du haut : le nom à gauche, les onglets au milieu, les boutons de la fenêtre à droite. Elle remplace la barre de
    /// titre de Windows, et c'est par elle qu'on déplace la fenêtre. Avec le thème Transparent, elle est posée sur sa propre vitre.
    /// </summary>
    internal sealed class Bandeau : Element
    {
        public const int Haut = 12, Onglets = 44;
        public static int Epaisseur { get { return Theme.Transparent ? Onglets + 12 : Onglets; } }
        public static int Fin { get { return Haut + Epaisseur + 12; } }
        private static int Bord { get { return Theme.Transparent ? 14 : 0; } }

        public float Fumee = 0.6f;
        public RectangleF Commandes; // la petite barre en relief qui porte les boutons de la fenêtre
        public float Limite;         // là où commence ce qu'il y a après le nom
        public float Fermeture;      // là où commencent les boutons de droite

        public Bandeau()
        {
            Role = AccessibleRole.TitleBar;
        }

        /// <summary>Place réservée au nom, dans la barre.</summary>
        public static float LargeurNom
        {
            get { return D(Bord + 38) + Metre.Largeur("Alizé", Police.De(17, 700)) + D(8) + Metre.Largeur(Programme.Version, Police.De(13, 400)); }
        }

        /// <summary>Place la barre et ses boutons, puis les onglets : au milieu, ou décalés quand la fenêtre est étroite.</summary>
        public void Disposer(float largeur, Segments onglets, params BoutonFenetre[] boutons)
        {
            Zone = new RectangleF(D(24), D(Haut), largeur - 2 * D(24), D(Epaisseur));
            BoutonFenetre petite = boutons.FirstOrDefault(b => b.Quoi == Commande.Petite);
            BoutonFenetre[] barre = boutons.Where(b => b != petite).ToArray();
            float h = D(34), y = (float)Math.Round(Zone.Y + (Zone.Height - h) / 2), l = D(6) + barre.Length * D(36);
            Commandes = new RectangleF(Zone.Right - D(Bord * 0.7f) - l, y, l, h);
            for (int i = 0; i < barre.Length; i++) barre[i].Zone = new RectangleF(Commandes.X + D(3) + i * D(36), y, D(36), h);
            Fermeture = Commandes.X;
            if (petite != null)
            {
                petite.Zone = new RectangleF(Commandes.X - D(8) - h, y, h, h);
                Fermeture = petite.Zone.X;
            }

            Limite = Fermeture;
            if (onglets == null) return;
            float w = onglets.LargeurIdeale(), t = D(Onglets), droite = Fermeture - D(12), gauche = Zone.X + D(Bord / 2);
            w = Math.Min(w, droite - gauche);
            float x = Math.Min((largeur - w) / 2, droite - w);
            onglets.Zone = new RectangleF((float)Math.Round(Math.Max(gauche, x)), Zone.Y + (Zone.Height - t) / 2, w, t);
            Limite = onglets.Zone.X;
        }

        public override void Dessiner(Graphics g)
        {
            if (Theme.Transparent) Relief.Panneau(g, Zone, Zone.Height / 2, Fumee);
            float place = Limite - Zone.X, x = Zone.X + D(Bord);
            if (place < D(Bord + 34)) return;
            Logo(g, new RectangleF(x + D(2), Zone.Y + (Zone.Height - D(26)) / 2, D(26), D(26)));
            if (place < LargeurNom + D(6)) return;
            Font nom = Police.De(17, 700);
            float l = Metre.Largeur("Alizé", nom);
            Peindre.Texte(g, "Alizé", nom, Theme.Texte, new RectangleF(x + D(38), Zone.Y, l + 4, Zone.Height));
            Peindre.Texte(g, Programme.Version, Police.De(13, 400), Theme.Secondaire, new RectangleF(x + D(38) + l + D(8), Zone.Y + D(1), D(60), Zone.Height));
        }

        public void DessinerCommandes(Graphics g)
        {
            Relief.Bouton(g, Commandes, Commandes.Height / 2, Relief.Vitre, false, 0, false);
        }

        /// <summary>La courbe de l'icône, dans la couleur choisie.</summary>
        public static void Logo(Graphics g, RectangleF r)
        {
            float e = r.Width / 24f;
            Func<float, float, PointF> p = (x, y) => new PointF(r.X + (x - 3.4f) * e, r.Y + (y - 3.4f) * e);
            using (var c = new GraphicsPath())
            using (var s = new Pen(Theme.Vif, 3.2f * e) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                c.AddBezier(p(5.6f, 19.2f), p(9.6f, 19.2f), p(9.3f, 8.9f), p(13.6f, 8.9f));
                c.AddBezier(p(13.6f, 8.9f), p(18.4f, 8.9f), p(17.4f, 20.8f), p(24.6f, 20.8f));
                g.DrawPath(s, c);
            }

            PointF b = p(23.6f, 20.8f);
            float d = 8.2f * e;
            Relief.Bouton(g, new RectangleF(b.X - d / 2, b.Y - d / 2, d, d), d / 2, Theme.Ivoire, true, 0, false);
        }
    }

    internal enum Commande { Reduire, Agrandir, Fermer, Petite }

    /// <summary>Réduire, agrandir ou fermer la fenêtre.</summary>
    internal sealed class BoutonFenetre : Element
    {
        private readonly Commande _c;
        public Func<bool> Agrandie = () => false;
        public Commande Quoi { get { return _c; } }
        public Action Clic;

        public BoutonFenetre(Commande c, Action clic)
        {
            _c = c;
            Clic = clic;
            Role = AccessibleRole.PushButton;
            Nom = Langue.T(c == Commande.Reduire ? "Réduire" : c == Commande.Agrandir ? "Agrandir" : c == Commande.Petite ? "Petite fenêtre" : "Fermer");
        }

        public override bool Cliquable { get { return true; } }

        public override void Activer()
        {
            if (Clic != null) Clic();
        }

        public override void Dessiner(Graphics g)
        {
            float u = Echelle.Facteur, x = Zone.X + Zone.Width / 2, y = Zone.Y + Zone.Height / 2 + (Enfonce ? D(1) : 0), r = 5 * u;
            if (_c == Commande.Petite) Relief.Bouton(g, Zone, Zone.Height / 2, Relief.Vitre, false, Survol, Enfonce); // à part des trois autres
            else if (Survol > 0.01f)
            {
                Color c = _c == Commande.Fermer ? Theme.Alerte : Color.White;
                Peindre.Remplir(g, RectangleF.Inflate(Zone, 0, -D(3)), Zone.Height / 2 - D(3), Theme.Alpha(c, Survol * (_c == Commande.Fermer ? 0.85f : 0.16f)));
            }

            Color encre = _c == Commande.Fermer && Survol > 0.5f ? Theme.Encre : Theme.SurBouton;
            using (var s = new Pen(encre, 1.6f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (_c == Commande.Reduire) g.DrawLine(s, x - r, y, x + r, y);
                else if (_c == Commande.Petite)
                {
                    // Un grand cadre ouvert, et la petite fenêtre dans son coin.
                    using (var p = new GraphicsPath())
                    {
                        float c = 3 * u;
                        p.AddLine(x - r * 0.35f, y + r, x - r * 1.1f + c / 2, y + r);
                        p.AddArc(x - r * 1.1f, y + r - c, c, c, 90, 90);
                        p.AddArc(x - r * 1.1f, y - r, c, c, 180, 90);
                        p.AddArc(x + r * 1.1f - c, y - r, c, c, 270, 90);
                        p.AddLine(x + r * 1.1f, y - r + c / 2, x + r * 1.1f, y - r * 0.25f);
                        g.DrawPath(s, p);
                    }

                    Peindre.Remplir(g, new RectangleF(x + r * 0.05f, y + r * 0.25f, r * 1.25f, r * 0.95f), 1.6f * u, encre);
                }
                else if (_c == Commande.Fermer)
                {
                    g.DrawLine(s, x - r * 0.9f, y - r * 0.9f, x + r * 0.9f, y + r * 0.9f);
                    g.DrawLine(s, x - r * 0.9f, y + r * 0.9f, x + r * 0.9f, y - r * 0.9f);
                }
                else if (!Agrandie())
                {
                    using (GraphicsPath p = Peindre.Arrondi(new RectangleF(x - r, y - r, 2 * r, 2 * r), 2.4f * u)) g.DrawPath(s, p);
                }
                else
                {
                    using (GraphicsPath p = Peindre.Arrondi(new RectangleF(x - r, y - r * 0.55f, 1.55f * r, 1.55f * r), 2 * u)) g.DrawPath(s, p);
                    g.DrawLines(s, new[] { new PointF(x - r * 0.35f, y - r), new PointF(x + r * 0.7f, y - r), new PointF(x + r, y - r * 0.7f), new PointF(x + r, y + r * 0.35f) });
                }
            }
        }
    }
}
