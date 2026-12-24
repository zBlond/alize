using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Alize
{
    /// <summary>
    /// La petite fenêtre : seulement les températures, au-dessus des autres fenêtres.
    /// On la tire où on veut, un clic rouvre Alizé.
    /// </summary>
    internal sealed class MiniFenetre : Form
    {
        private string _cle = "";
        private bool _tenue, _bouge;
        private Point _prise, _depart;

        public Action Ouvrir;
        public Action<Point> Posee;
        public Action<Control, Point> MenuDemande;

        public MiniFenetre()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = Langue.T("Alizé, petite fenêtre");
            Size = new Size(10, 10);
            TopMost = true;
            Cursor = Cursors.Hand;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                if (Systeme.Windows) p.ExStyle |= 0x80000 | 0x8 | 0x80 | 0x8000000; // en couches, au-dessus, hors de la barre des tâches, sans prendre le clavier
                return p;
            }
        }

        /// <summary>Met les températures à jour. Sans place retenue, elle se pose en bas à droite, au-dessus de l'horloge.</summary>
        public void Montrer(Instantane i, Point? place)
        {
            if (_tenue) return;
            string cle = Superposition.Cle(i);
            if (cle == _cle && Visible) return;
            using (Bitmap b = Superposition.Dessiner(i))
            {
                Point p = Placer(b.Size, place, Visible);
                _cle = cle;
                if (!IsHandleCreated) CreateHandle();
                Superposition.Afficher(this, b, p.X, p.Y);
                _derniere = new Rectangle(p, b.Size);
            }

            if (!Visible) Show();
        }

        private Rectangle _derniere; // là où on l'a vue pour la dernière fois

        /// <summary>Où la poser. En jeu, l'affichage prend cette même place.</summary>
        public Point Placer(Size taille, Point? place, bool suivre)
        {
            Point p;
            Rectangle ici = Visible ? Bounds : _derniere;
            if (suivre && !ici.IsEmpty)
            {
                // Le contenu change de largeur : le bord le plus proche de l'écran ne bouge pas.
                Rectangle e = Screen.FromRectangle(ici).WorkingArea;
                p = new Point(ici.Left + ici.Width / 2 > e.Left + e.Width / 2 ? ici.Right - taille.Width : ici.Left, ici.Top);
            }
            else if (place.HasValue) p = place.Value;
            else
            {
                Rectangle e = Screen.PrimaryScreen.WorkingArea;
                p = new Point(e.Right - taille.Width, e.Bottom - taille.Height);
            }

            return Garder(new Rectangle(p, taille), Screen.AllScreens.Select(e => e.WorkingArea).ToArray());
        }

        public void Cacher()
        {
            if (Visible) _derniere = Bounds;
            _cle = "";
            _tenue = false;
            if (Visible) Hide();
        }

        /// <summary>Ramène la petite fenêtre dans l'écran le plus proche : un écran débranché ne doit pas la faire disparaître.</summary>
        internal static Point Garder(Rectangle r, Rectangle[] ecrans)
        {
            var milieu = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            Rectangle e = ecrans.OrderBy(z =>
            {
                double dx = Math.Max(0, Math.Max(z.Left - milieu.X, milieu.X - z.Right)), dy = Math.Max(0, Math.Max(z.Top - milieu.Y, milieu.Y - z.Bottom));
                return dx * dx + dy * dy;
            }).First();
            return new Point(Math.Max(e.Left, Math.Min(r.X, e.Right - r.Width)), Math.Max(e.Top, Math.Min(r.Y, e.Bottom - r.Height)));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            _tenue = true;
            _bouge = false;
            _prise = Cursor.Position;
            _depart = Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_tenue) return;
            Point p = Cursor.Position;
            int dx = p.X - _prise.X, dy = p.Y - _prise.Y;
            if (!_bouge && Math.Abs(dx) + Math.Abs(dy) < 6) return; // une main qui tremble n'est pas un déplacement
            _bouge = true;
            Location = new Point(_depart.X + dx, _depart.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                if (MenuDemande != null) MenuDemande(this, e.Location);
                return;
            }

            if (e.Button != MouseButtons.Left || !_tenue) return;
            _tenue = false;
            if (!_bouge)
            {
                Sons.Jouer(Son.Clic);
                Ouvrir();
                return;
            }

            Location = Garder(Bounds, Screen.AllScreens.Select(s => s.WorkingArea).ToArray());
            Posee(Location);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && MouseButtons != MouseButtons.Left) _tenue = false;
        }
    }
}
