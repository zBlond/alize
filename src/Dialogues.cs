using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Alize
{
    /// <summary>Titre, texte, éventuellement quelque chose au milieu, et les boutons en bas à droite.</summary>
    internal abstract class DialogueSimple : Dialogue
    {
        protected readonly Libelle Titre, Texte;
        protected readonly Bouton Oui, Non;

        protected DialogueSimple()
        {
            Titre = Ajouter(new Libelle("", 20, 700));
            Texte = Ajouter(Libelle.Second(""));
            Texte.Lignes = true;
            Oui = Ajouter(new Bouton("", Genre.Vif, 36, () => QuandOui()));
            Non = Ajouter(new Bouton("", Genre.Verre, 36, () => QuandNon()));
        }

        protected abstract void QuandOui();
        protected abstract void QuandNon();

        /// <summary>Place ce qu'il y a entre le texte et les boutons. Renvoie la hauteur prise.</summary>
        protected virtual float Milieu(float x, float y, float largeur)
        {
            return 0;
        }

        protected void Remplir(string titre, string texte, string oui, string non)
        {
            Titre.Texte = titre;
            Texte.Texte = texte;
            Oui.Visible = oui != null;
            Oui.Genre = oui == Langue.T("Fermer") ? Genre.Verre : Genre.Vif; // fermer n'est pas une action à mettre en avant
            if (oui != null) Oui.Texte = oui;
            Non.Visible = non != null;
            if (non != null) Non.Texte = non;
            Oui.Actif = Non.Actif = true;
            if (Scene != null) Scene.Reorganiser();
        }

        public override float Disposer(float largeur)
        {
            float m = D(24), l = largeur - 2 * m, y = D(20);
            Titre.Zone = new RectangleF(m, y, l, D(32));
            y += D(32) + D(8);
            float h = Texte.HauteurPour(l);
            Texte.Zone = new RectangleF(m, y, l, h + D(2));
            y += h + D(18);
            float milieu = Milieu(m, y, l);
            if (milieu > 0) y += milieu + D(18);
            float droite = largeur - m;
            if (Oui.Visible) droite = Oui.ADroite(droite, y) - D(8);
            if (Non.Visible) Non.ADroite(droite, y);
            if (Oui.Visible || Non.Visible) y += D(36);
            return y + D(24);
        }
    }

    /// <summary>Les explications d'un encadré : le nom de chaque réglage, et ce qu'il fait.</summary>
    internal sealed class DialogueInfos : Dialogue
    {
        private readonly Libelle _titre;
        private readonly List<Libelle> _noms = new List<Libelle>(), _textes = new List<Libelle>();
        private readonly Bouton _fermer, _autre;

        public DialogueInfos(string titre, IEnumerable<string[]> lignes, string autre = null, Action clic = null)
        {
            LargeurVoulue = 560;
            _titre = Ajouter(new Libelle(titre, 20, 700));
            foreach (string[] l in lignes)
            {
                _noms.Add(Ajouter(new Libelle(l[0], 15, 500)));
                _textes.Add(Ajouter(Libelle.Second(l[1])));
                _textes[_textes.Count - 1].Lignes = true;
            }

            if (autre != null) _autre = Ajouter(new Bouton(autre, Genre.Verre, 36, clic));
            _fermer = Ajouter(new Bouton(Langue.T("Fermer"), Genre.Verre, 36, Annuler));
        }

        public override void Annuler()
        {
            Scene.FermerDialogue();
        }

        public override float Disposer(float largeur)
        {
            float m = D(24), l = largeur - 2 * m, haut = m + D(26), maxi = Scene == null ? float.MaxValue : Scene.Height - D(24);
            _titre.Zone = new RectangleF(m, m, l, D(26));
            float y = Colonne(0, _noms.Count, m, haut, l);
            if (y + D(16 + 36) + m > maxi && _noms.Count > 3)
            {
                // Fenêtre basse et longue liste : deux colonnes, pour que tout reste à l'écran.
                int moitie = (_noms.Count + 1) / 2;
                float demi = (l - m) / 2;
                y = Math.Max(Colonne(0, moitie, m, haut, demi), Colonne(moitie, _noms.Count, 2 * m + demi, haut, demi));
            }

            // Fenêtre très basse : le bouton monte à côté du titre, pour que tout reste à l'écran.
            bool serre = y + D(16 + 36) + m > maxi;
            float yb = serre ? m - D(5) : y + D(16), gauche = _fermer.ADroite(largeur - m, yb);
            if (_autre != null && serre) _autre.ADroite(gauche - D(8), yb);
            else if (_autre != null) _autre.AGauche(m, yb);
            return (serre ? y : _fermer.Zone.Bottom) + m;
        }

        private float Colonne(int de, int a, float x, float y, float l)
        {
            for (int i = de; i < a; i++)
            {
                y += D(8);
                _noms[i].Zone = new RectangleF(x, y, l, D(20));
                y += D(22);
                float h = _textes[i].HauteurPour(l) + D(1);
                _textes[i].Zone = new RectangleF(x, y, l, h);
                y += h;
            }

            return y;
        }
    }

    /// <summary>Une question avant quelque chose qu'on ne peut pas défaire d'un clic.</summary>
    internal sealed class DialogueQuestion : DialogueSimple
    {
        private readonly Action _oui;

        public DialogueQuestion(string titre, string texte, string oui, string non, Action suite)
        {
            _oui = suite;
            Remplir(titre, texte, oui, non);
        }

        protected override void QuandOui()
        {
            Scene s = Scene;
            s.FermerDialogue();
            if (_oui != null) _oui();
        }

        protected override void QuandNon()
        {
            Scene.FermerDialogue();
        }

        public override void Annuler()
        {
            Scene.FermerDialogue();
        }
    }

    /// <summary>Un mode par jeu, parmi les jeux déjà lancés sur ce PC.</summary>
    internal sealed class DialogueJeux : DialogueSimple
    {
        private const int Maxi = 6;
        private readonly Reglages _r;
        private readonly Action _modifie;
        private readonly List<Libelle> _noms = new List<Libelle>();
        private readonly List<Bouton> _choix = new List<Bouton>();
        private readonly List<string> _entiers = new List<string>();

        public DialogueJeux(Reglages r, List<JeuVu> vus, Action modifie)
        {
            _r = r;
            _modifie = modifie;
            // D'abord ceux qui ont déjà un mode, puis les plus récents.
            List<JeuVu> jeux = vus.Concat(r.Jeux.Where(j => vus.All(v => v.Cle != j.Cle)).Select(j => new JeuVu { Cle = j.Cle, Nom = j.Nom }))
                .OrderByDescending(j => Regle(j.Cle)).ThenByDescending(j => j.Vu).Take(Maxi).ToList();
            foreach (JeuVu jeu in jeux)
            {
                JeuVu j = jeu;
                _entiers.Add(j.Nom);
                _noms.Add(Ajouter(new Libelle(j.Nom, 15, 500)));
                var b = Ajouter(new Bouton("", Genre.Verre, 34, null) { Fleche = true });
                b.Clic = () => Scene.OuvrirChoix(b, Possibles(), Actuel(j.Cle), i =>
                {
                    Choisir(j, i);
                    Nommer(b, j);
                });
                Nommer(b, j);
                _choix.Add(b);
            }

            string texte = jeux.Count == 0
                ? Langue.T("Aucun jeu vu pour l'instant. Lance un jeu en plein écran : il apparaîtra ici.")
                : r.Portable
                    ? Langue.T("Alizé change de mode quand le jeu prend tout l'écran, puis revient à ton choix. En Frais, un jeu qui demande beaucoup au processeur peut perdre des images par seconde.")
                    : Langue.T("Alizé change de mode quand le jeu prend tout l'écran, puis revient à ton choix.");
            Remplir(Langue.T("Un mode par jeu"), texte, Langue.T("Fermer"), null);
        }

        private bool Regle(string cle)
        {
            return Actuel(cle) > 0;
        }

        private string[] Possibles()
        {
            return new[] { Langue.T("Comme d'habitude") }.Concat(_r.Portable
                ? new[] { Langue.T("Normal"), Langue.T("Frais") }
                : new[] { Mode.Silencieux, Mode.Equilibre, Mode.Performance, Mode.Perso }.Select(Francais.NomMode)).ToArray();
        }

        /// <summary>Place du choix dans la liste : 0 pour « Comme d'habitude ».</summary>
        private int Actuel(string cle)
        {
            ReglageJeu j = _r.Jeu(cle);
            return j == null ? 0 : _r.Portable ? j.Frais + 1 : Math.Max(0, j.Mode);
        }

        internal void Choisir(JeuVu jeu, int place)
        {
            ReglageJeu j = _r.Jeu(jeu.Cle);
            if (j == null)
            {
                if (place == 0) return;
                _r.Jeux.Add(j = new ReglageJeu { Cle = jeu.Cle });
            }

            j.Nom = jeu.Nom;
            if (_r.Portable) j.Frais = place - 1;
            else j.Mode = place == 0 ? -1 : place;
            if (j.Frais < 0 && j.Mode < 0) _r.Jeux.Remove(j);
            _modifie();
        }

        private void Nommer(Bouton b, JeuVu j)
        {
            b.Texte = Possibles()[Actuel(j.Cle)];
            b.Nom = j.Nom + Langue.T(" : ") + b.Texte;
        }

        protected override float Milieu(float x, float y, float largeur)
        {
            float l = Math.Min(largeur * 0.5f, Math.Max(D(190), Possibles().Max(c => Metre.Largeur(c, Police.De(15, 500))) + D(62)));
            // Fenêtre basse : les jeux les plus anciens de la liste s'effacent, les boutons restent toujours à l'écran.
            int tient = Scene == null ? _noms.Count : Math.Max(1, Math.Min(_noms.Count, (int)((Scene.Height - Scene.HautPage - y - D(18 + 36 + 24 + 16)) / D(42))));
            for (int i = 0; i < _noms.Count; i++)
            {
                _noms[i].Visible = _choix[i].Visible = i < tient;
                float place = largeur - l - D(12);
                _noms[i].Texte = Metre.Abreger(_entiers[i], Police.De(15, 500), place);
                _noms[i].Zone = new RectangleF(x, y + i * D(42), place, D(34));
                _choix[i].Zone = new RectangleF(x + largeur - l, y + i * D(42), l, D(34));
            }

            return _noms.Count == 0 ? 0 : tient * D(42) - D(8);
        }

        protected override void QuandOui()
        {
            Scene.FermerDialogue();
        }

        protected override void QuandNon()
        {
            Scene.FermerDialogue();
        }

        public override void Annuler()
        {
            Scene.FermerDialogue();
        }
    }

    /// <summary>Vérification des ventilos : explication, avancement, résultat.</summary>
    internal sealed class DialogueVerification : DialogueSimple
    {
        private enum Etape { Question, EnCours, Fin }

        private readonly Barre _barre;
        private Etape _etape;
        private bool _reprendre;

        public Action Lancer, Arreter;

        public DialogueVerification()
        {
            _barre = Ajouter(new Barre { Visible = false, Nom = Langue.T("Avancement de la vérification") });
            _etape = Etape.Question;
            Remplir(Langue.T("Vérifier tes ventilos"),
                Langue.T("Alizé va les accélérer, puis les ralentir un par un, pour voir lesquels il peut régler. Aucun ne sera arrêté.\n\nÇa prend environ une minute. Ferme tes jeux avant."),
                Langue.T("Lancer la vérification"), Langue.T("Plus tard"));
        }

        protected override void QuandOui()
        {
            if (_etape == Etape.Fin && !_reprendre)
            {
                Scene.FermerDialogue();
                return;
            }

            _etape = Etape.EnCours;
            _barre.Part = 0;
            _barre.Visible = true;
            Remplir(Langue.T("Vérification en cours"), Langue.T("C'est normal d'entendre les ventilos changer de vitesse."), null, Langue.T("Arrêter"));
            Lancer();
        }

        protected override void QuandNon()
        {
            if (_etape != Etape.EnCours)
            {
                Scene.FermerDialogue();
                return;
            }

            Non.Actif = false;
            Arreter();
        }

        public override void Annuler()
        {
            if (_etape != Etape.EnCours) Scene.FermerDialogue();
        }

        protected override float Milieu(float x, float y, float largeur)
        {
            _barre.Zone = new RectangleF(x, y, largeur, D(8));
            return _barre.Visible ? D(8) : 0;
        }

        public override void Montrer(Instantane i)
        {
            if (_etape == Etape.EnCours && i.VerificationEnCours) _barre.Part = i.Avancement;
        }

        public void Finir(ResultatVerification r, Mode mode)
        {
            _etape = Etape.Fin;
            _reprendre = !r.Terminee;
            _barre.Visible = false;
            if (!r.Terminee)
            {
                Remplir(Langue.T("Vérification arrêtée"), r.Arret ?? Langue.T("Les ventilos sont revenus au réglage du BIOS."), Langue.T("Recommencer"), Langue.T("Plus tard"));
                return;
            }

            int oui = r.Ventilos.Count(v => v.Repond), tous = r.Ventilos.Count;
            string titre, texte;
            if (tous == 0)
            {
                titre = Langue.T("Aucun ventilo trouvé");
                texte = Langue.T("Cette carte mère ne montre aucun ventilo à Alizé. Ils sont peut-être branchés sur l'alimentation ou sur un boîtier à part. Les températures marchent quand même.");
            }
            else if (oui == 0)
            {
                titre = Langue.T("Tes ventilos ne répondent pas");
                texte = Langue.T("Ils tournent, mais ils ignorent les ordres. Souvent, c'est un ventilo à 3 broches : dans le BIOS, passe sa prise en mode « DC » ou « Voltage », puis recommence.\n\nSinon, tu peux les régler directement dans le BIOS.");
            }
            else
            {
                titre = tous == 1 ? Langue.T("Ton ventilo est réglable")
                    : oui == tous ? Langue.F("Tes {0} ventilos sont réglables", oui)
                    : Langue.F(oui == 1 ? "1 ventilo réglable sur {1}" : "{0} ventilos réglables sur {1}", oui, tous);
                texte = string.Join("\n", r.Ventilos.Select(v => v.Repond ? Langue.F("{0} : c'est bon, jusqu'à {1}", v.Nom, Francais.Tours(v.ToursMax)) : Langue.F("{0} : ne répond pas, le BIOS s'en occupe", v.Nom)).ToArray());
                texte += "\n\n" + (mode == Mode.Bios
                    ? Langue.T("Tu peux maintenant choisir un mode sur l'accueil.")
                    : Langue.F("Le mode {0} est en route. Tu peux en changer sur l'accueil.", Francais.NomMode(mode)));
            }

            Remplir(titre, texte, Langue.T("Continuer"), null);
        }
    }

    /// <summary>Test de refroidissement : trois minutes à fond, puis un verdict.</summary>
    internal sealed class DialogueEssai : DialogueSimple
    {
        private enum Etape { Question, EnCours, Fin }

        private readonly Libelle _temperature;
        private readonly Barre _barre;
        private Etape _etape;
        private bool _demarre;

        public Action Lancer, Arreter, Oublier;

        public DialogueEssai(bool portable)
        {
            _temperature = Ajouter(new Libelle("–", 36, 600) { Visible = false });
            _barre = Ajouter(new Barre { Visible = false, Nom = Langue.T("Avancement du test") });
            Remplir(Langue.T("Tester le refroidissement"),
                portable
                    ? Langue.T("Le processeur va travailler à fond pendant trois minutes, et Alizé regarde jusqu'où il chauffe. Branche ton portable, pose-le sur une table et ferme tes jeux.\n\nLe test s'arrête tout seul s'il reste à 98°.")
                    : Langue.T("Le processeur va travailler à fond pendant trois minutes, et Alizé regarde jusqu'où il chauffe. Ferme tes jeux et tes gros logiciels avant.\n\nLe test s'arrête tout seul à 90°."),
                Langue.T("Lancer le test"), Langue.T("Annuler"));
        }

        protected override void QuandOui()
        {
            if (_etape == Etape.Fin)
            {
                Fermer();
                return;
            }

            _etape = Etape.EnCours;
            _temperature.Visible = _barre.Visible = true;
            Remplir(Langue.T("Test en cours"), Langue.T("Mesure au repos."), null, Langue.T("Arrêter"));
            Lancer();
        }

        protected override void QuandNon()
        {
            if (_etape == Etape.EnCours)
            {
                Non.Actif = false;
                Arreter();
            }
            else Fermer();
        }

        private void Fermer()
        {
            Scene s = Scene;
            if (_etape == Etape.Fin) Oublier();
            s.FermerDialogue();
        }

        public override void Annuler()
        {
            if (_etape != Etape.EnCours) Fermer();
        }

        protected override float Milieu(float x, float y, float largeur)
        {
            if (!_barre.Visible) return 0;
            _temperature.Zone = new RectangleF(x, y - D(6), largeur, D(46));
            _barre.Zone = new RectangleF(x, y + D(52), largeur, D(8));
            return D(60);
        }

        public override void Montrer(Instantane i)
        {
            if (_etape != Etape.EnCours) return;
            EtatEssai e = i.Essai;
            if (e.EnCours)
            {
                _demarre = true;
                _barre.Part = e.Avancement;
                _temperature.Texte = Francais.Degres(e.Temperature);
                float reste = EssaiRefroidissement.DureeChauffe - e.Secondes;
                Texte.Texte = e.Secondes <= 0 ? Langue.T("Mesure au repos.") : Langue.F("Processeur à fond. Encore {0}.", Reste(reste));
                return;
            }

            if (!_demarre || e.Verdict == Verdict.Aucun) return;
            Finir(e);
        }

        private static string Reste(float secondes)
        {
            int s = Math.Max(5, (int)Math.Ceiling(secondes / 5) * 5);
            return s < 60 ? Langue.F("{0} secondes", s) : s / 60 + " min" + (s % 60 == 0 ? "" : " " + (s % 60).ToString("00"));
        }

        /// <summary>« 4° de moins qu'au test précédent, le 12 décembre. » C'est ce qu'on veut savoir après un nettoyage.</summary>
        internal static string Comparer(EtatEssai e)
        {
            if (e.Avant == null) return "";
            int ecart = (int)Math.Round(EssaiRefroidissement.Resume(e)) - (int)Math.Round(e.Avant.Degres);
            string jour = e.Avant.Date.ToString(Langue.T("d MMMM"), Francais.Culture);
            if (!e.Portable && e.Avant.Mode != (int)e.Mode) jour = Langue.F("{0} en mode {1}", jour, Francais.NomMode((Mode)e.Avant.Mode));
            if (e.Portable && e.Avant.Frais != e.Frais) jour = Langue.F("{0} en mode {1}", jour, Langue.T(e.Avant.Frais ? "Frais" : "Normal"));
            return " " + (Math.Abs(ecart) < 2 ? Langue.F("Autant qu'au test précédent, le {0}.", jour)
                : Langue.F(ecart < 0 ? "{0}° de moins qu'au test précédent, le {1}." : "{0}° de plus qu'au test précédent, le {1}.", Math.Abs(ecart), jour));
        }

        public void Finir(EtatEssai e)
        {
            _etape = Etape.Fin;
            _temperature.Visible = _barre.Visible = false;
            bool p = e.Portable;
            string mesure = (p
                ? Langue.F("De {0} au repos à {1} après trois minutes à fond, avec une pointe à {2}.", Francais.Degres(e.Depart), Francais.Degres(e.Stable), Francais.Degres(e.Max))
                : Langue.F("De {0} au repos à {1} à fond, en mode {2}.", Francais.Degres(e.Depart), Francais.Degres(e.Max), Francais.NomMode(e.Mode))) + Comparer(e) + "\n\n";
            switch (e.Verdict)
            {
                case Verdict.TresBon:
                    Remplir(Langue.T("Très bon refroidissement"), mesure + Langue.T("Ton PC a de la marge, même l'été."), Langue.T("Fermer"), null);
                    break;
                case Verdict.Bon:
                    Remplir(Langue.T("Bon refroidissement"), mesure + Langue.T("C'est normal quand le processeur est à fond. Rien à changer."), Langue.T("Fermer"), null);
                    break;
                case Verdict.Juste:
                    Remplir(Langue.T("Refroidissement un peu juste"), mesure + Langue.T(p
                        ? "C'est courant sur un portable fin. Surélève l'arrière et souffle de l'air sec dans les grilles, PC éteint."
                        : "Essaie le mode Performance. Si ça ne change rien, dépoussière le ventirad et les filtres."), Langue.T("Fermer"), null);
                    break;
                case Verdict.TropChaud:
                    if (p)
                        Remplir(Langue.T("Ton portable atteint sa limite"), Langue.F("Le processeur est resté à {0} et ralentit pour se protéger.", Francais.Degres(e.Stable > 0 ? e.Stable : e.Max)) + "\n\n"
                            + Langue.T("Souffle de l'air sec dans les grilles, PC éteint, et surélève l'arrière. Si ça continue, fais changer la pâte thermique."), Langue.T("Fermer"), null);
                    else
                        Remplir(Langue.T("Ton processeur chauffe trop"), Langue.F("Il a atteint {0} après {1} secondes à fond, en mode {2}.", Francais.Degres(e.Max), Math.Max(1, Math.Round(e.Secondes)), Francais.NomMode(e.Mode)) + "\n\n"
                            + Langue.T("Vérifie que le ventirad tourne et qu'il est bien fixé, puis dépoussière-le. Si ça continue, il faut changer la pâte thermique."), Langue.T("Fermer"), null);
                    break;
                default:
                    Remplir(Langue.T("Test arrêté"), Langue.T("Il n'est pas allé au bout, donc pas de verdict. Tu peux le relancer quand tu veux."), Langue.T("Fermer"), null);
                    break;
            }
        }
    }

    /// <summary>Premier lancement, depuis le dossier Téléchargements : une seule carte, une seule action.</summary>
    internal sealed class PageBienvenue : PageCartes
    {
        private readonly Carte _carte;
        private readonly Libelle _titre, _texte, _alerte;
        private readonly Interrupteur _demarrage;
        private readonly Bouton _installer, _annuler;
        private readonly bool _miseAJour;

        public Action<bool> Installer;
        public Action Fermer;

        public PageBienvenue(string versionInstallee, bool avecWindows, bool faceit, bool portable)
        {
            _miseAJour = versionInstallee != null;
            _carte = AjouterCarte(true);
            _titre = Ajouter(new Libelle("", 36, 600));
            _texte = Ajouter(Libelle.Second(""));
            _texte.Lignes = true;
            _alerte = Ajouter(new Libelle(Langue.T("FACEIT est installé sur ce PC. Son anti-triche refuse PawnIO : pour jouer dessus, il faudra désinstaller Alizé et PawnIO."), 15, 500)
            {
                Lignes = true, Visible = faceit, Couleur = () => Theme.Alerte
            });
            _demarrage = Ajouter(new Interrupteur(Langue.T("Démarrer avec Windows"), null, null));
            _demarrage.Poser(avecWindows);
            _installer = Ajouter(new Bouton("", Genre.Vif, 38, () => Installer(_demarrage.Oui)));
            _annuler = Ajouter(new Bouton(Langue.T("Annuler"), Genre.Verre, 38, () => Fermer()));

            if (_miseAJour)
            {
                bool meme = versionInstallee == Programme.Version;
                _titre.Texte = meme ? Langue.T("Réinstaller Alizé") : "Alizé " + Programme.Version;
                _texte.Texte = meme
                    ? Langue.T("Cette version est déjà installée. Tes réglages sont gardés.")
                    : Langue.F("Remplace la version {0}. Tes réglages sont gardés, et tu pourras revenir en arrière.", versionInstallee);
                _installer.Texte = meme ? Langue.T("Réinstaller") : Langue.T("Mettre à jour");
            }
            else
            {
                _titre.Texte = "Alizé";
                _texte.Texte = Langue.T(portable ? "Les températures de ton portable, en direct et sur sept jours." : "Les températures de ton PC et le réglage de tes ventilos au même endroit.") + "\n\n"
                                + Langue.T("L'installation ajoute PawnIO, le pilote signé qui lit les capteurs.") + (faceit ? "" : " " + Langue.T("L'anti-triche de FACEIT le refuse."));
                _installer.Texte = Langue.T("Installer");
            }
        }

        public void EnCours()
        {
            _texte.Texte = Langue.T("Installation en cours. Ça prend quelques secondes.");
            _installer.Actif = _annuler.Actif = _demarrage.Actif = false;
            Scene.Reorganiser();
        }

        public void Echec(string pourquoi)
        {
            _titre.Texte = Langue.T("Ça n'a pas marché");
            _texte.Texte = pourquoi;
            _installer.Texte = Langue.T("Réessayer");
            _installer.Actif = _annuler.Actif = _demarrage.Actif = true;
            Scene.Reorganiser();
        }

        public override float Disposer(float largeur)
        {
            float x = D(Marge), l = largeur - 2 * x;
            float gx = x + D(28), gl = Math.Min(l - D(56), Math.Max(D(300), l * 0.43f)), y = D(30);
            _titre.Zone = new RectangleF(gx, y, l - D(56), D(48));
            y += D(60);
            _texte.Zone = new RectangleF(gx, y, gl, _texte.HauteurPour(gl) + D(2));
            y = _texte.Zone.Bottom;
            if (_alerte.Visible)
            {
                _alerte.Zone = new RectangleF(gx, y + D(12), gl, _alerte.HauteurPour(gl) + D(2));
                y = _alerte.Zone.Bottom;
            }

            // La carte remplit la fenêtre, et la page défile si le texte demande plus de place.
            float h = Math.Max(y + D(16 + 126), Scene == null ? 0 : Scene.Height - Scene.HautPage - D(Marge));
            _carte.Zone = new RectangleF(x, 0, l, h);
            _carte.Image = ImageVentilo.Cadrer(new RectangleF(gx + gl + D(20), D(28), l + x - D(28) - gx - gl - D(20), h - D(56)));
            _demarrage.Zone = new RectangleF(gx, h - D(122), gl, D(Interrupteur.Ligne));
            float suite = _installer.AGauche(gx, h - D(68));
            _annuler.AGauche(suite + D(8), h - D(68));
            return h;
        }
    }
}
