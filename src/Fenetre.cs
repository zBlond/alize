using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace Alize
{
    internal sealed class Fenetre : Form
    {
        private const string FiltreReglages = "Réglages Alizé (*.json)|*.json";

        private readonly bool _demo;
        private readonly bool _installateur;
        private readonly string[] _args;
        private readonly Reglages _reglages;
        private readonly Moteur _moteur;

        private readonly Scene _scene = new Scene();
        private readonly Segments _onglets;
        private Page[] _pages;
        private PageAccueil _accueil;
        private PageReglages _pageReglages;
        private readonly PageBienvenue _bienvenue;

        // la barre du haut et la vitre
        private readonly Bandeau _bandeau = new Bandeau();
        private BoutonFenetre[] _commandes;
        private readonly ControleVitre _controle;
        private readonly Regard _regard;
        private bool _placement;     // Windows est en train de placer la fenêtre
        private bool _cadreRetire;
        private DateTime _dernierPas;
        private Point _derniereSouris;
        private int _lents;
        private bool _flouLourd, _flouRetire;

        private readonly Enregistreur _enregistreur;
        private string _aDire;       // quelque chose s'est passé fenêtre cachée : on le dit quand on la rouvre
        private bool _vue;           // la fenêtre se voit : ni cachée, ni réduite, ni derrière un jeu
        private bool _sansQuestion;  // une autre version attend notre fermeture
        private readonly NotifyIcon _horloge;
        private readonly MenuItem[] _menuModes, _menuFrais;
        private readonly Timer _veilleMaj = new Timer { Interval = 45000 };
        private readonly EtatMaj _maj = new EtatMaj();
        private DateTime _derniereMaj = DateTime.MinValue; // dernière fois que GitHub a répondu
        private bool _chercheMaj;

        private Instantane _dernier = new Instantane();
        private Mode _modeVoulu = Mode.Bios;
        private bool _reduit;
        private bool _quitter;
        private bool _demarre;
        private bool _dejaPrevenu;
        private DateTime _debutChaleur = DateTime.MaxValue;
        private DateTime _derniereAlerte = DateTime.MinValue;

        private Superposition _affichage;
        private MiniFenetre _mini;
        private bool _petit; // Alizé est réduit à sa petite fenêtre
        private bool _affichageRate; // il a échoué une fois
        private Rectangle _ecranJeu;
        private bool? _force; // null : l'affichage suit le jeu ; sinon, choix fait au clavier
        private bool _enJeu;
        private bool _raccourciPose;

        public Fenetre(Func<IMateriel> fabrique, bool demo, string[] args, IEcran ecran, Func<IMateriel, ICharge> charge)
        {
            _demo = demo;
            _args = args;
            _installateur = args.Contains("--page-bienvenue") || (!demo && !Installation.LanceeDepuisInstallation);
            _reduit = args.Contains("--reduit") && !_installateur;
            if (!_installateur) Fichiers.Reparer<Reglages>(Dossiers.Reglages);
            _reglages = Reglages.Lire(Dossiers.Reglages);
            _enregistreur = new Enregistreur(r => r.Enregistrer(Dossiers.Reglages)) { Change = echec => Sur(() => DireEchec(echec)) };
            if (_reglages.Perdus) _aDire = Langue.T("Tes réglages étaient illisibles. Alizé est reparti de zéro.");
            Theme.Appliquer(_reglages);
            Langue.Choisir(_reglages.CodeLangue);

            Text = "Alizé";
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Hex(0x0E0F13);
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle zone = Screen.PrimaryScreen.WorkingArea;
            bool connue = _reglages.LargeurFenetre >= 640 && _reglages.HauteurFenetre >= 460;
            Size voulue = _installateur ? new Size(980, 600) : connue ? new Size(_reglages.LargeurFenetre, _reglages.HauteurFenetre) : new Size(Echelle.Largeur, Echelle.Hauteur);
            ClientSize = new Size(
                Math.Min((int)(voulue.Width * Echelle.Ecran), zone.Width - (int)(20 * Echelle.Ecran)),
                Math.Min((int)(voulue.Height * Echelle.Ecran), zone.Height - (int)(50 * Echelle.Ecran)));
            MinimumSize = new Size((int)(640 * Echelle.Ecran), (int)(460 * Echelle.Ecran));
            if (!_installateur && _reglages.Agrandie) WindowState = FormWindowState.Maximized;
            Icon = Icone(Size.Empty);
            Controls.Add(_scene);
            _scene.TailleFinie = NoterTaille;
            _scene.SansCadre = true;
            _scene.DialogueChange = AppliquerVitre; // derrière un dialogue, le Bureau est flouté lui aussi

            Vitre.Active = Theme.Verre && (Systeme.Windows ? _reglages.SansVerre != Systeme.VersionWindows() : FauxBureau());
            _controle = new ControleVitre(this, _scene, FinControleVitre);
            _regard = new Regard(_scene, () => SeVoit() && !_dernier.EnJeu && _scene.DialogueOuvert == null);

            _commandes = new[]
            {
                new BoutonFenetre(Commande.Petite, PasserEnPetit) { Bulle = Langue.T("Petite fenêtre") + "\n" + Langue.T("Seulement les températures, au-dessus des autres fenêtres. Un clic dessus rouvre Alizé. En jeu, elle laisse passer les clics. Jamais sur Valorant.") },
                new BoutonFenetre(Commande.Reduire, () => WindowState = FormWindowState.Minimized),
                new BoutonFenetre(Commande.Agrandir, () => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized) { Agrandie = () => WindowState == FormWindowState.Maximized },
                new BoutonFenetre(Commande.Fermer, Close)
            };
            _scene.AjouterFixe(_bandeau);

            if (_installateur)
            {
                string installee = demo ? (Etat("maj") ? "0.1" : null) : Installation.VersionDe(Installation.Exe);
                _bienvenue = new PageBienvenue(installee, installee == null || demo || Installation.DemarrerAvecWindows, demo ? Etat("faceit") : Installation.FaceitInstalle, _reglages.Portable)
                {
                    Installer = LancerInstallation,
                    Fermer = Close
                };
                _commandes = _commandes.Where(b => b.Quoi != Commande.Petite).ToArray();
                foreach (BoutonFenetre b in _commandes) _scene.AjouterFixe(b);
                _scene.DisposerFixes = l =>
                {
                    _bandeau.Disposer(l, null, _commandes);
                    _scene.HautPage = Echelle.D(Bandeau.Fin);
                };
                _scene.Montrer(_bienvenue);
                return;
            }

            _moteur = new Moteur(fabrique, _reglages, !demo, ecran, charge);
            _moteur.Publie += i => Sur(() => Afficher(i));
            _moteur.VerificationFinie += r => Sur(() => FinVerification(r));

            _onglets = new Segments(Langue.T("Accueil")) { Change = Aller };
            _scene.AjouterFixe(_onglets);
            foreach (BoutonFenetre b in _commandes) _scene.AjouterFixe(b);
            _scene.DisposerFixes = l =>
            {
                _bandeau.Disposer(l, _onglets, _commandes);
                _scene.HautPage = Echelle.D(Bandeau.Fin);
            };

            ConstruirePages();

            _menuFrais = new[] { false, true }.Select(f => new MenuItem("", (s, e) => ChoisirFrais(f)) { RadioCheck = true }).ToArray();
            _menuModes = Enumerable.Range(0, 5).Select(i => new MenuItem(Francais.NomMode((Mode)i), (s, e) => ChoisirMode((Mode)i)) { RadioCheck = true }).ToArray();

            if (!demo || args.Contains("--horloge"))
            {
                // Le vrai menu de Windows, comme celui des autres applis : c'est lui qui le dessine.
                MenuSombre.Autoriser();
                var ouvrir = new MenuItem("", (s, e) => Montrer()) { DefaultItem = true };
                var quitter = new MenuItem("", (s, e) => Quitter());
                var trait = new MenuItem("-");
                var menu = new ContextMenu();
                menu.MenuItems.Add(ouvrir);
                menu.MenuItems.Add(trait);
                menu.MenuItems.AddRange(_menuModes);
                menu.MenuItems.AddRange(_menuFrais);
                menu.MenuItems.Add("-");
                menu.MenuItems.Add(quitter);
                Action nommer = () =>
                {
                    ouvrir.Text = Langue.T("Ouvrir Alizé");
                    quitter.Text = Langue.T("Quitter");
                    for (int i = 0; i < 2; i++)
                    {
                        _menuFrais[i].Text = Langue.T(i == 0 ? "Mode Normal" : "Mode Frais");
                        _menuFrais[i].Checked = _reglages.Frais == (i == 1);
                        _menuFrais[i].Visible = _reglages.Portable;
                    }

                    for (int i = 0; i < _menuModes.Length; i++)
                    {
                        _menuModes[i].Checked = i == _reglages.Mode;
                        _menuModes[i].Text = Francais.NomMode((Mode)i);
                        _menuModes[i].Visible = !_reglages.Portable;
                    }
                };
                nommer();
                menu.Popup += (s, e) => nommer();
                _horloge = new NotifyIcon { Text = "Alizé", ContextMenu = menu, Visible = true, Icon = Icone(SystemInformation.SmallIconSize) }; // la même que dans la barre des tâches
                _horloge.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Montrer(); };
                _horloge.BalloonTipClicked += (s, e) => Montrer();
            }

            _veilleMaj.Tick += (s, e) => VeillerMaj();
            _veilleMaj.Start();
            _scene.Montrer(_accueil);
        }

        /// <summary>Les textes et les onglets dépendent de la langue et du type de PC : on refait les pages quand ils changent.</summary>
        private void ConstruirePages()
        {
            _accueil = new PageAccueil
            {
                PiloteAbsent = _demo ? Etat("pilote") : Installation.PiloteAbsent,
                ModeDemande = ChoisirMode,
                FraisDemande = ChoisirFrais,
                Maj = _maj,
                MettreAJour = MettreAJour,
                Verifier = () => DemanderVerification(Mode.Equilibre),
                Tester = DemanderTest,
                InstallerPilote = ReparerPilote,
                Diagnostic = CopierDiagnostic,
                NonEnregistre = () => _enregistreur.Echec
            };
            var ventilos = new PageVentilos(_reglages)
            {
                Modifie = Modifier,
                Verifier = () => DemanderVerification(_dernier.Verifie ? (Mode)_reglages.Mode : Mode.Equilibre),
                UtiliserPerso = () => ChoisirMode(Mode.Perso),
                ParJeu = ChoisirParJeu,
                Reperer = id =>
                {
                    _moteur.Reperer(id);
                    _scene.Dire(Langue.T("Ce ventilo tourne à fond pendant 6 secondes. Écoute lequel accélère."));
                }
            };
            var historique = new PageHistorique(_moteur.Historique)
            {
                Copier = t => Copier(t, Langue.T("Bilan copié. Tu peux le coller dans un message.")),
                Nettoye = () => _scene.Ouvrir(new DialogueQuestion(Langue.T("Tu as nettoyé ton PC ?"),
                    Langue.T("Alizé oublie ses anciennes mesures et recommence la comparaison depuis aujourd'hui."), Langue.T("Repartir de zéro"), Langue.T("Annuler"),
                    () =>
                    {
                        _reglages.AvisPoussiere = 0;
                        Modifier();
                        _moteur.NettoyageFait();
                    }))
            };
            _pageReglages = new PageReglages(_reglages, _demo)
            {
                Modifie = Modifier,
                ThemeChange = ChangerTheme,
                VerreRefuse = Theme.Verre && !Vitre.Active,
                Exporter = Exporter,
                Importer = Importer,
                Revenir = DemanderRetour,
                Diagnostic = CopierDiagnostic,
                ChercherMaintenant = ChercherMaintenant,
                TypeChange = ChangerType,
                LangueChange = ChangerLangue,
                ParJeu = ChoisirParJeu,
                NonEnregistre = () => _enregistreur.Echec,
                AffichageChange = () =>
                {
                    _force = null;
                    _affichageRate = false;
                    PoserRaccourci();
                    MettreAJourAffichage(_dernier);
                }
            };
            // Sur un portable, il n'y a pas de ventilo à régler : la page disparaît.
            _pages = _reglages.Portable ? new Page[] { _accueil, historique, _pageReglages } : new Page[] { _accueil, ventilos, historique, _pageReglages };
            _onglets.Noms = _reglages.Portable
                ? new[] { Langue.T("Accueil"), Langue.T("Historique"), Langue.T("Réglages") }
                : new[] { Langue.T("Accueil"), Langue.T("Ventilos"), Langue.T("Historique"), Langue.T("Réglages") };
        }

        private void ChangerLangue(string code)
        {
            _reglages.CodeLangue = code;
            Langue.Choisir(code);
            foreach (ReglageVentilo v in _reglages.Ventilos) v.Nom = Langue.Renommer(v.Nom, Langue.Anglais);
            RefairePages();
        }

        private void ChangerType(bool portable)
        {
            _reglages.ChoisirType(portable);
            Theme.Appliquer(_reglages);
            _dernier.Portable = portable;
            RefairePages();
        }

        private void RefairePages()
        {
            Modifier();
            bool pris = _pageReglages.EstPris;
            _scene.EnUneFois(() =>
            {
                ConstruirePages();
                _pageReglages.RaccourciPris = pris;
                Ouvrir<PageReglages>();
            });
        }

        private void Ouvrir<T>() where T : Page
        {
            int i = Array.FindIndex(_pages, p => p is T);
            if (i >= 0) Aller(i);
        }

        // --- ouverture et fermeture --------------------------------------------

        protected override void SetVisibleCore(bool visible)
        {
            // Lancé avec Windows : on démarre directement près de l'horloge.
            if (_reduit && visible)
            {
                _reduit = false;
                if (!IsHandleCreated) CreateHandle();
                visible = false;
            }

            base.SetVisibleCore(visible);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _cadreRetire = Systeme.Windows;
            AppliquerVitre();
            if (_installateur) return;
            _raccourciPose = false;
            PoserRaccourci();
            if (_demarre) return;
            _demarre = true;
            if (Systeme.Windows)
            {
                SystemEvents.PowerModeChanged += ChangementAlimentation;
                SystemEvents.SessionEnding += FinDeSession;
            }

            _moteur.Demarrer();
        }

        public void Montrer()
        {
            Sur(() =>
            {
                _petit = false;
                if (_mini != null) _mini.Cacher();
                MettreAJourAffichage(_dernier);
                Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
                BringToFront();
                Rattraper();
            });
        }

        /// <summary>Une version plus récente s'installe ou on désinstalle : on se ferme sans rien demander.</summary>
        public void Ceder()
        {
            _sansQuestion = true;
            Quitter();
        }

        public void Quitter()
        {
            Sur(() =>
            {
                _quitter = true;
                Close();
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_installateur && !_quitter && !_demo && e.CloseReason == CloseReason.UserClosing && _reglages.ResterPresHorloge)
            {
                e.Cancel = true;
                Hide();
                if (!_dejaPrevenu && _horloge != null)
                {
                    _dejaPrevenu = true;
                    _horloge.ShowBalloonTip(5000, Langue.T("Alizé continue"), _reglages.Portable ? Langue.T("Il reste près de l'horloge et surveille les températures.") : Langue.T("Il reste près de l'horloge et s'occupe de tes ventilos."), ToolTipIcon.None);
                }

                return;
            }

            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Terminer();
            base.OnFormClosed(e);
        }

        private void Terminer()
        {
            _regard.Dispose();
            _controle.Dispose();
            if (_moteur == null || !_demarre) return;
            _demarre = false;
            NoterTaille();
            bool garde = _enregistreur.Vider(); // en premier : à l'extinction du PC, Windows ne laisse que quelques secondes
            Hide(); // rendre les ventilos prend un instant, inutile de laisser une fenêtre figée
            if (Systeme.Windows)
            {
                SystemEvents.PowerModeChanged -= ChangementAlimentation;
                SystemEvents.SessionEnding -= FinDeSession;
                if (_raccourciPose) UnregisterHotKey(Handle, 1);
            }

            if (_affichage != null) _affichage.Dispose();
            _affichage = null;
            _petit = false;
            if (_mini != null) _mini.Dispose();
            _mini = null;
            if (_horloge != null) _horloge.Visible = false;
            _moteur.Arreter(); // rend les ventilos au BIOS
            if (!garde && !_sansQuestion && !_demo)
                MessageBox.Show(Langue.T("Tes derniers réglages n'ont pas pu être enregistrés. Vérifie qu'il reste de la place sur le disque."), "Alizé", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void FinDeSession(object s, SessionEndingEventArgs e)
        {
            _quitter = _sansQuestion = true;
            _enregistreur.Vider();
            Sur(Terminer);
        }

        private void ChangementAlimentation(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) _moteur.EntrerEnVeille();
            else if (e.Mode == PowerModes.Resume) _moteur.SortirDeVeille();
        }

        private void Sur(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(a);
                else a();
            }
            catch (InvalidOperationException)
            {
                // La fenêtre vient de se fermer.
            }
        }

        // --- navigation -----------------------------------------------------------

        private void Aller(int onglet)
        {
            _scene.EnUneFois(() =>
            {
                _onglets.Choisi = onglet;
                _scene.Montrer(_pages[onglet]);
                _pages[onglet].Montrer(_dernier);
            });
            _scene.Update(); // tout de suite, sans attendre que la souris s'arrête
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == (Keys.Alt | Keys.F4)) // sans menu système, on ne compte pas sur Windows pour ça
            {
                Close();
                return true;
            }

            if (_pages != null && _scene.DialogueOuvert == null)
            {
                if (k == (Keys.Control | Keys.Tab)) { Aller((_onglets.Choisi + 1) % _pages.Length); return true; }
                if (k == (Keys.Control | Keys.Shift | Keys.Tab)) { Aller((_onglets.Choisi + _pages.Length - 1) % _pages.Length); return true; }
            }

            return base.ProcessCmdKey(ref m, k);
        }

        // --- affichage --------------------------------------------------------------

        private void Afficher(Instantane i)
        {
            if (_moteur == null) return;
            if (_demo && Etat("conflit")) i.Conflit = Langue.T("le SIV de Gigabyte");
            _dernier = i;
            _vue = SeVoit();
            if (_vue) Rattraper();
            MettreAJourHorloge(i);
            MettreAJourAffichage(i);
            MettreAJourMini(i);
            _moteur.Regarde = _vue;
            _moteur.Montre = _vue || _affichage != null && _affichage.Visible || _mini != null && _mini.Visible;
            SurveillerChaleur(i);
            SurveillerPoussiere(i);
        }

        /// <summary>Quelqu'un peut-il voir la fenêtre ? Cachée, réduite ou derrière un jeu en plein écran, on ne la dessine pas.</summary>
        private bool SeVoit()
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return false;
            return !_dernier.EnJeu || !Superposition.Couvre(this);
        }

        /// <summary>Met à l'écran les dernières mesures.</summary>
        private void Rattraper()
        {
            _vue = true;
            if (_scene.PageOuverte != null) _scene.PageOuverte.Montrer(_dernier);
            if (_scene.DialogueOuvert != null) _scene.DialogueOuvert.Montrer(_dernier);
            if (_aDire == null) return;
            _scene.Dire(_aDire);
            _aDire = null;
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (_moteur == null || _vue || !Visible || WindowState == FormWindowState.Minimized) return;
            _moteur.Regarde = _moteur.Montre = true;
            Rattraper();
        }

        /// <summary>Retient la taille de la fenêtre pour la prochaine ouverture.</summary>
        private void NoterTaille()
        {
            if (_moteur == null || !Visible || WindowState == FormWindowState.Minimized) return;
            bool agrandie = WindowState == FormWindowState.Maximized;
            int l = agrandie ? _reglages.LargeurFenetre : (int)Math.Round(ClientSize.Width / Echelle.Ecran), h = agrandie ? _reglages.HauteurFenetre : (int)Math.Round(ClientSize.Height / Echelle.Ecran);
            if (agrandie == _reglages.Agrandie && l == _reglages.LargeurFenetre && h == _reglages.HauteurFenetre) return;
            _reglages.Agrandie = agrandie;
            _reglages.LargeurFenetre = l;
            _reglages.HauteurFenetre = h;
            _enregistreur.Demander(_reglages);
        }

        /// <summary>Les réglages ne s'enregistrent plus, ou de nouveau.</summary>
        private void DireEchec(bool echec)
        {
            if (_scene.PageOuverte != null) _scene.PageOuverte.Montrer(_dernier);
            string texte = Langue.T(echec ? "Tes réglages ne s'enregistrent pas. Vérifie qu'il reste de la place sur le disque." : "Tes réglages s'enregistrent de nouveau.");
            if (_vue) _scene.Dire(texte);
            else if (echec && _horloge != null) _horloge.ShowBalloonTip(8000, "Alizé", texte, ToolTipIcon.Warning);
        }

        private void ChoisirMode(Mode m)
        {
            if (m != Mode.Bios && (!_dernier.Verifie || _dernier.NombreReglables == 0))
            {
                DemanderVerification(m);
                return;
            }

            _reglages.Mode = (int)m;
            _dernier.Mode = m;
            if (_dernier.Raison == Raison.Choisi) _dernier.ModeEffectif = m;
            Modifier();
            _scene.PageOuverte.Montrer(_dernier);
        }

        /// <summary>Mode Normal ou Frais. La première fois, la perte de puissance est annoncée avant de changer quoi que ce soit.</summary>
        private void ChoisirFrais(bool frais)
        {
            if (frais && !_reglages.FraisAverti)
            {
                if (!Visible) Montrer();
                _scene.PageOuverte.Montrer(_dernier);
                _scene.Ouvrir(new DialogueQuestion(Langue.T("Passer en mode Frais ?"),
                    Langue.T("Ton processeur ne montera plus à fond. Il chauffera moins, mais tu perds un peu de puissance.\n\nDans la plupart des jeux, ça se voit à peine. Ça se voit plus quand un jeu ou un logiciel demande beaucoup au processeur. Tu peux revenir en Normal quand tu veux."),
                    Langue.T("Passer en Frais"), Langue.T("Rester en Normal"), () =>
                    {
                        _reglages.FraisAverti = true;
                        ChoisirFrais(true);
                    }));
                return;
            }

            _reglages.Frais = _dernier.FraisVoulu = frais;
            Modifier();
            _scene.PageOuverte.Montrer(_dernier);
        }

        private void ChoisirParJeu()
        {
            _scene.Ouvrir(new DialogueJeux(_reglages, _dernier.Jeux, Modifier));
        }

        // --- nouvelles versions ----------------------------------------------------------

        private void VeillerMaj()
        {
            _veilleMaj.Interval = 3600000;
            if (_demo) return;
            if (!_maj.Avancement.HasValue) MiseAJour.Nettoyer();
            ChercherSiBesoin(false);
        }

        /// <summary>
        /// Fenêtre ouverte : tout de suite, au plus une fois par heure. Lancé avec Windows : la minuterie attend 45 secondes,
        /// le temps que le réseau arrive et que le PC finisse de démarrer, puis une fois par jour.
        /// </summary>
        private void ChercherSiBesoin(bool ouverte)
        {
            if (_demo || !MiseAJour.Possible || !_reglages.ChercherMaj || _dernier.EnJeu || !MiseAJour.Due(DateTime.UtcNow, _derniereMaj, ouverte)) return;
            Chercher(null);
        }

        /// <summary>Demandé dans les réglages : on dit toujours ce qu'on a trouvé.</summary>
        private void ChercherMaintenant()
        {
            _pageReglages.Recherche(true);
            Chercher((s, joint) =>
            {
                _pageReglages.Recherche(false);
                if (s != null) Ouvrir<PageAccueil>(); // l'annonce et son bouton sont là
                else _scene.Dire(joint ? Langue.T("Tu as déjà la dernière version.") : Langue.T("GitHub ne répond pas. Vérifie ta connexion et réessaie."));
            });
        }

        private Action<Sortie, bool> _suiteMaj;

        private void Chercher(Action<Sortie, bool> suite)
        {
            if (suite != null) _suiteMaj = suite; // une recherche est déjà en route : elle répondra aussi au bouton
            if (_chercheMaj) return;
            _chercheMaj = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool joint = _demo;
                Sortie s = _demo ? null : MiseAJour.Chercher(out joint);
                Sur(() =>
                {
                    _chercheMaj = false;
                    if (joint) _derniereMaj = DateTime.UtcNow;
                    if (s != null) Annoncer(s);
                    Action<Sortie, bool> dire = _suiteMaj;
                    _suiteMaj = null;
                    if (dire != null) dire(s, joint);
                });
            });
        }

        private void Annoncer(Sortie s)
        {
            if (_maj.Avancement.HasValue) return;
            _maj.Sortie = s;
            _maj.Erreur = null;
            _accueil.Montrer(_dernier);
            if (_horloge == null || Visible || _dernier.EnJeu || _reglages.MajVue == s.Version) return;
            _reglages.MajVue = s.Version; // annoncée une seule fois près de l'horloge, puis elle attend sur l'accueil
            Modifier();
            _horloge.ShowBalloonTip(8000, Langue.F("Alizé {0} est sortie", s.Version), Langue.T("Ouvre Alizé pour te mettre à jour en un clic."), ToolTipIcon.None);
        }

        private void MettreAJour()
        {
            if (_maj.Sortie == null || _maj.Avancement.HasValue || _demo) return;
            Sortie s = _maj.Sortie;
            _maj.Avancement = 0;
            _maj.Erreur = null;
            _accueil.Montrer(_dernier);
            var fil = new Thread(() =>
            {
                string erreur = MiseAJour.Telecharger(s, MiseAJour.Fichier, p => Sur(() =>
                {
                    _maj.Avancement = p;
                    _accueil.Montrer(_dernier);
                }));
                try
                {
                    // C'est la nouvelle version qui ferme celle-ci et prend sa place.
                    if (erreur == null) Process.Start(new ProcessStartInfo(MiseAJour.Fichier, "--mettre-a-jour") { UseShellExecute = false, WorkingDirectory = Installation.Dossier });
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Lancement de la mise à jour", e);
                    erreur = Langue.T("La nouvelle version n'a pas pu s'ouvrir. Réessaie plus tard.");
                }

                Sur(() =>
                {
                    if (erreur == null) return;
                    _maj.Avancement = null;
                    _maj.Erreur = erreur;
                    _accueil.Montrer(_dernier);
                });
            }) { IsBackground = true };
            fil.Start();
        }

        private void DemanderVerification(Mode ensuite)
        {
            if (_reglages.Portable) return;
            if (!_dernier.Pret || _accueil.PiloteAbsent)
            {
                _scene.Dire(_accueil.PiloteAbsent ? Langue.T("Installe d'abord le pilote des capteurs, sur l'accueil.") : Langue.T("Alizé lit encore les capteurs. Réessaie dans un instant."));
                return;
            }

            if (!Visible) Montrer();
            _modeVoulu = ensuite;
            _scene.Ouvrir(new DialogueVerification { Lancer = _moteur.Verifier, Arreter = _moteur.AnnulerVerification });
        }

        private void DemanderTest()
        {
            if (_dernier.EnJeu && !_demo)
            {
                _scene.Dire(Langue.T("Ferme ton jeu avant de lancer le test."));
                return;
            }

            _scene.Ouvrir(new DialogueEssai(_reglages.Portable) { Lancer = _moteur.TesterRefroidissement, Arreter = _moteur.ArreterTest, Oublier = _moteur.OublierTest });
        }

        private void FinVerification(ResultatVerification r)
        {
            if (r.Terminee)
            {
                _reglages.Ventilos = r.Ventilos;
                _reglages.CarteVerifiee = r.Carte;
                _reglages.Mode = (int)(r.Ventilos.Any(v => v.Repond) ? _modeVoulu : Mode.Bios);
                Modifier();
                if (_scene.PageOuverte is PageVentilos) _scene.PageOuverte.Ouvrir();
            }

            var d = _scene.DialogueOuvert as DialogueVerification;
            if (d != null) d.Finir(r, (Mode)_reglages.Mode);
            if (!Visible) Montrer();
        }

        private void Modifier()
        {
            _reglages.Assainir();
            _moteur.Appliquer(_reglages);
            _enregistreur.Demander(_reglages);
        }

        private void ChangerTheme()
        {
            bool verre = Theme.Verre;
            Theme.Appliquer(_reglages);
            Echelle.Adapter(_scene.Width, _scene.Height);
            if (verre != Theme.Verre)
            {
                // Rechoisir le thème Transparent relance l'essai, même si ce Windows l'avait refusé.
                Vitre.Active = Theme.Verre && (Systeme.Windows || FauxBureau());
                if (Vitre.Active) ControlerVitre();
            }

            AppliquerVitre();
            _scene.Reorganiser();
        }

        private void CopierDiagnostic()
        {
            _moteur.DemanderDiagnostic(t => Sur(() => Copier(t, Langue.T("Diagnostic copié. Tu peux le coller dans un message."))));
        }

        private void Copier(string texte, string confirmation)
        {
            try
            {
                Clipboard.SetText(texte);
                _scene.Dire(confirmation);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Copie", e);
                _scene.Dire(Langue.T("La copie n'a pas marché. Réessaie."));
            }
        }

        // --- sauvegarde des réglages --------------------------------------------------

        private void Exporter()
        {
            using (var d = new SaveFileDialog { Filter = Langue.T(FiltreReglages), FileName = Langue.T("Réglages Alizé.json"), Title = Langue.T("Enregistrer mes réglages"), OverwritePrompt = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _scene.Dire(_reglages.Exporter(d.FileName) ? Langue.T("Réglages enregistrés.") : Langue.T("Impossible d'écrire à cet endroit. Choisis un autre dossier."));
            }
        }

        private void Importer()
        {
            using (var d = new OpenFileDialog { Filter = Langue.T(FiltreReglages), Title = Langue.T("Charger des réglages") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                ChargerReglages(d.FileName);
            }
        }

        internal void ChargerReglages(string chemin)
        {
            Reglages autre = Reglages.Importer(chemin);
            if (autre == null)
            {
                _scene.Dire(Langue.T("Ce fichier ne contient pas de réglages Alizé."));
                return;
            }

            _reglages.Reprendre(autre, _dernier.Carte);
            var mode = (Mode)_reglages.Mode;
            bool verifie = _reglages.CarteVerifiee == _dernier.Carte && _reglages.Ventilos.Any(v => v.Repond);
            if (_reglages.Portable) verifie = true; // rien à vérifier sur un portable
            if (mode != Mode.Bios && !verifie) _reglages.Mode = (int)Mode.Bios; // réglages d'un autre PC : on vérifie d'abord les ventilos d'ici
            Modifier();
            ChangerTheme();
            PoserRaccourci();
            Langue.Choisir(_reglages.CodeLangue);
            RefairePages();
            _scene.Dire(mode != Mode.Bios && !verifie ? Langue.F("Réglages chargés. Vérifie tes ventilos pour reprendre le mode {0}.", Francais.NomMode(mode)) : Langue.T("Réglages chargés."));
        }

        private void DemanderRetour()
        {
            string v = _demo ? "0.1" : Installation.VersionPrecedente();
            if (v == null) return;
            _scene.Ouvrir(new DialogueQuestion(Langue.F("Revenir à la version {0} ?", v),
                Langue.F("Alizé se ferme et l'ancienne version s'ouvre à la place. Tes réglages sont gardés.\n\nPour retrouver la {0}, il faudra relancer son fichier.", Programme.Version),
                Langue.F("Revenir à la {0}", v), Langue.F("Garder la {0}", Programme.Version), () =>
                {
                    if (_demo) return;
                    if (!Installation.RemettrePrecedente())
                    {
                        _scene.Dire(Langue.F("Ça n'a pas marché. Rien n'a changé, tu es toujours en version {0}.", Programme.Version));
                        return;
                    }

                    Relancer(Installation.Exe);
                }));
        }

        private void Relancer(string exe)
        {
            _quitter = true;
            Process.Start(new ProcessStartInfo(exe, "--attendre " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
            Close();
        }

        // --- affichage en jeu ------------------------------------------------------------

        private void PoserRaccourci()
        {
            if (!Systeme.Windows || !IsHandleCreated || _pageReglages == null) return;
            if (_raccourciPose == _reglages.AffichageJeu) return;
            if (_reglages.AffichageJeu)
            {
                _raccourciPose = RegisterHotKey(Handle, 1, 0x2 | 0x4 | 0x4000, 0x78); // Ctrl + Maj + F9, sans répétition
                _pageReglages.RaccourciPris = !_raccourciPose;
            }
            else
            {
                UnregisterHotKey(Handle, 1);
                _raccourciPose = false;
                _pageReglages.RaccourciPris = false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == 1) BasculerAffichage();
            if (!Systeme.Windows)
            {
                base.WndProc(ref m);
                return;
            }

            switch (m.Msg)
            {
                case 0x0083: // WM_NCCALCSIZE : le contenu monte jusqu'en haut. Les trois autres bords restent ceux de Windows.
                    int haut = Marshal.ReadInt32(m.LParam, 4);
                    base.WndProc(ref m);
                    // Agrandie, la fenêtre dépasse de l'écran de l'épaisseur de son cadre.
                    Marshal.WriteInt32(m.LParam, 4, haut + (IsZoomed(Handle) ? SystemInformation.FrameBorderSize.Height + GetSystemMetrics(92) : 0));
                    return;

                case 0x0084: // WM_NCHITTEST
                    base.WndProc(ref m);
                    if (m.Result.ToInt64() == 1) m.Result = new IntPtr(Toucher(m.LParam.ToInt64()));
                    return;

                case 0x0047: // WM_WINDOWPOSCHANGED
                    _placement = true;
                    try { base.WndProc(ref m); }
                    finally { _placement = false; }
                    _scene.BordHaut = WindowState == FormWindowState.Normal ? (int)(6 * Echelle.Ecran) : 0;
                    return;

                case 0x0214: // WM_SIZING
                case 0x0216: // WM_MOVING
                    SurveillerFlou();
                    break;

                case 0x0232: // WM_EXITSIZEMOVE
                    if (_flouRetire)
                    {
                        _flouRetire = false;
                        AppliquerVitre();
                    }

                    break;

                case 0x001A: // WM_SETTINGCHANGE : les effets de transparence viennent peut-être de changer
                    if (Theme.Transparent && Theme.Floute && Vitre.Floutee != Vitre.PeutFlouter) AppliquerVitre();
                    break;
            }

            base.WndProc(ref m);
        }

        /// <summary>Partie de la fenêtre sous la souris, pour Windows : 1 le contenu, 2 la barre qui la déplace, 12 à 14 le bord du haut.</summary>
        private int Toucher(long l)
        {
            var ecran = new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
            Point p = _scene.PointToClient(ecran);
            if (_scene.BordHaut > 0 && p.Y < _scene.BordHaut)
            {
                int coin = 3 * _scene.BordHaut;
                return p.X < coin ? 13 : p.X >= _scene.Width - coin ? 14 : 12;
            }

            return _scene.PourDeplacer(p) ? 2 : 1;
        }

        /// <summary>
        /// Windows Forms croit que la fenêtre a encore sa barre de titre : en la rouvrant, il l'agrandirait un peu à chaque fois.
        /// Windows sait déjà la remettre à sa place, on ne le laisse donc pas s'en mêler.
        /// </summary>
        protected override void SetBoundsCore(int x, int y, int l, int h, BoundsSpecified quoi)
        {
            if (_placement && _cadreRetire) return;
            base.SetBoundsCore(x, y, l, h, quoi);
        }

        /// <summary>
        /// Windows dessine lui-même les boutons réduire, agrandir et fermer sous notre image : derrière une vitre, on les voyait
        /// en double. Il ne le fait que pour une fenêtre qui a un menu système. Le reste ne change pas : déplacement, ancrage, Alt + F4.
        /// </summary>
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                if (Systeme.Windows) p.Style = (p.Style & ~0x00080000) | 0x00020000 | 0x00010000; // sans WS_SYSMENU, mais toujours réductible et agrandissable
                return p;
            }
        }

        protected override Size SizeFromClientSize(Size contenu)
        {
            Size s = base.SizeFromClientSize(contenu);
            if (!Systeme.Windows) return s;
            Size cadre = base.SizeFromClientSize(Size.Empty);
            return new Size(s.Width, contenu.Height + cadre.Width / 2); // la barre de titre et le bord du haut n'existent plus
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Une fenêtre transparente ne se remplit pas : ce serait un éclair opaque à chaque changement de taille.
            if (!Theme.Transparent) base.OnPaintBackground(e);
        }

        // --- la vitre ------------------------------------------------------------------

        /// <summary>Met la fenêtre en accord avec le thème choisi et ce que Windows permet maintenant.</summary>
        private void AppliquerVitre()
        {
            if (!IsHandleCreated) return;
            bool flou = Theme.Transparent && (Theme.Floute || _scene.DialogueOuvert != null) && Vitre.PeutFlouter;
            Vitre.Poser(Handle, Theme.Transparent, flou);
            Bord();
        }

        /// <summary>Une fois par version de Windows : si on a déjà vu la vitre marcher ici, on ne la vérifie plus.</summary>
        private void ControlerVitre()
        {
            if (!Systeme.Windows) return;
            if (_args.Contains("--sans-controle")) return;
            if (_reglages.AvecVerre == Systeme.VersionWindows()) Vitre.Etat = "on voit à travers";
            else _controle.Lancer();
        }

        private void FinControleVitre(bool ok)
        {
            string windows = Systeme.VersionWindows();
            Journal.Ecrire("Verre : " + Vitre.Etat);
            string avant = _reglages.SansVerre + _reglages.AvecVerre;
            _reglages.SansVerre = ok ? "" : windows;
            _reglages.AvecVerre = ok ? windows : "";
            if (!ok)
            {
                Vitre.Active = false;
                AppliquerVitre();
                _scene.Reorganiser();
                if (_pageReglages != null) _pageReglages.VerreRefuse = true;
            }

            if (avant != _reglages.SansVerre + _reglages.AvecVerre && _moteur != null) Modifier();
        }

        /// <summary>
        /// Selon les versions de Windows, le flou ralentit la fenêtre quand on la déplace. Dans ce cas, il s'efface
        /// pendant le geste et revient à la fin.
        /// </summary>
        private void SurveillerFlou()
        {
            if (!Vitre.Floutee || _flouRetire) return;
            DateTime m = DateTime.UtcNow;
            Point p = Cursor.Position;
            bool loin = Math.Max(Math.Abs(p.X - _derniereSouris.X), Math.Abs(p.Y - _derniereSouris.Y)) > 30;
            double ms = (m - _dernierPas).TotalMilliseconds;
            _lents = loin && ms > 45 && ms < 1000 ? _lents + 1 : loin ? 0 : _lents;
            _dernierPas = m;
            _derniereSouris = p;
            if (_lents >= 4) _flouLourd = true;
            if (!_flouLourd) return;
            _flouRetire = true;
            Vitre.Teinter(Handle, 0);
        }

        /// <summary>Pour les essais hors de Windows : une image de Bureau à la place du vrai.</summary>
        private static bool FauxBureau()
        {
            string f = Environment.GetEnvironmentVariable("ALIZE_FOND");
            if (string.IsNullOrEmpty(f)) return false;
            if (Vitre.FauxBureau == null) Vitre.FauxBureau = new Bitmap(f);
            return true;
        }

        private static Icon Icone(Size taille)
        {
            using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("image.icone.ico"))
                return taille.IsEmpty ? new Icon(s) : new Icon(s, taille);
        }

        internal void BasculerAffichage()
        {
            bool montre = _affichage != null && _affichage.Visible;
            _force = !montre;
            _affichageRate = false;
            _ecranJeu = Superposition.EcranActif();
            MettreAJourAffichage(_dernier);
        }

        private void MettreAJourAffichage(Instantane i)
        {
            if (_enJeu && !i.EnJeu) _force = null; // partie finie : l'affichage redevient automatique
            _enJeu = i.EnJeu;
            if (_affichageRate || !i.Pret || !Superposition.Voulue(_reglages.AffichageJeu, _petit, i.EnJeu, i.CleJeu, _force))
            {
                if (_affichage != null) _affichage.Cacher();
                return;
            }

            try
            {
                if (_affichage == null) _affichage = new Superposition();
                if (!_reglages.AffichageJeu)
                {
                    // La petite fenêtre était ouverte : elle laisse sa place à la même, traversée par les clics.
                    if (_mini == null) PreparerMini();
                    _affichage.Montrer(i, "petite " + _reglages.MiniX + " " + _reglages.MiniY, t => _mini.Placer(t, PlaceMini, true));
                    return;
                }

                if (!_affichage.Visible && !_force.HasValue) _ecranJeu = Superposition.EcranActif();
                _affichage.Montrer(i, _reglages.CoinAffichage, _ecranJeu.IsEmpty ? Superposition.EcranActif() : _ecranJeu);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Affichage en jeu", e);
                _affichageRate = true; // on n'insiste pas à chaque seconde : prochain essai au clic sur le réglage, ou au prochain lancement
                _aDire = Langue.T("L'affichage en jeu n'a pas marché. Copie le diagnostic, dans Réglages.");
            }
        }

        // --- petite fenêtre -------------------------------------------------------------

        private void PasserEnPetit()
        {
            if (!_dernier.Pret || _dernier.Mesures.All(m => (m.Famille != Famille.Processeur && m.Famille != Famille.CarteGraphique) || !m.Valeur.HasValue))
            {
                _scene.Dire(Langue.T("Alizé n'a pas encore de température à montrer."));
                return;
            }

            _petit = true;
            MettreAJourAffichage(_dernier);
            MettreAJourMini(_dernier);
            if (_petit) Hide();
        }

        private Point? PlaceMini { get { return _reglages.MiniX == int.MinValue ? (Point?)null : new Point(_reglages.MiniX, _reglages.MiniY); } }

        private void PreparerMini()
        {
            _mini = new MiniFenetre
            {
                Ouvrir = Montrer,
                Posee = p =>
                {
                    _reglages.MiniX = p.X;
                    _reglages.MiniY = p.Y;
                    Modifier();
                },
                MenuDemande = (c, p) => { if (_horloge != null) _horloge.ContextMenu.Show(c, p); }
            };
        }

        /// <summary>Pendant un jeu, elle s'efface : un clic perdu rouvrirait Alizé en pleine partie. L'affichage en jeu prend sa place, voir Superposition.Voulue.</summary>
        private void MettreAJourMini(Instantane i)
        {
            if (!_petit) return;
            try
            {
                if (_mini == null) PreparerMini();
                if (i.EnJeu) _mini.Cacher();
                else _mini.Montrer(i, PlaceMini);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Petite fenêtre", e);
                Montrer();
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) _scene.Liberer();
            _vue = Visible;
            if (_moteur != null) _moteur.Regarde = _moteur.Montre = Visible;
            if (Visible && !_demo && !_installateur && DemarrageAuto.Connu == null) DemarrageAuto.Demander(null); // la réponse sera prête en ouvrant Réglages
            if (Visible && IsHandleCreated && _moteur != null) ChercherSiBesoin(true);
        }

        // --- près de l'horloge ----------------------------------------------------------

        private void MettreAJourHorloge(Instantane i)
        {
            if (_horloge == null || !i.Pret) return;
            Mesure cpu = i.Mesure(Famille.Processeur), gpu = i.Mesure(Famille.CarteGraphique);
            string bulle = i.Portable ? "Alizé" : "Alizé, " + Francais.NomMode(i.ModeEffectif);
            if (cpu != null && cpu.Valeur.HasValue) bulle += "\n" + Langue.T("Processeur") + " " + Francais.Degres(cpu.Valeur);
            if (gpu != null && gpu.Valeur.HasValue) bulle += "\n" + Langue.T("Carte graphique") + " " + Francais.Degres(gpu.Valeur);
            if (bulle.Length > 63) bulle = bulle.Substring(0, 63);
            if (_horloge.Text != bulle) _horloge.Text = bulle;
        }

        private void SurveillerChaleur(Instantane i)
        {
            if (!_reglages.Alerte || _horloge == null || i.Essai.EnCours) return;
            Mesure chaud = i.Mesures.Where(m => (m.Famille == Famille.Processeur || m.Famille == Famille.CarteGraphique) && m.Valeur >= _reglages.SeuilAlerte)
                .OrderByDescending(m => m.Valeur).FirstOrDefault();
            if (chaud == null)
            {
                _debutChaleur = DateTime.MaxValue;
                return;
            }

            // Dix secondes au-dessus du seuil, et pas plus d'un message toutes les dix minutes.
            DateTime m2 = DateTime.UtcNow;
            if (_debutChaleur == DateTime.MaxValue) _debutChaleur = m2;
            if ((m2 - _debutChaleur).TotalSeconds < 10 || (m2 - _derniereAlerte).TotalMinutes < 10) return;
            _derniereAlerte = m2;
            Sons.Jouer(Son.Alerte);
            _horloge.ShowBalloonTip(8000, Langue.F("{0} à {1}", Francais.NomFamille(chaud.Famille), Francais.Degres(chaud.Valeur)),
                Langue.F("Ça dépasse la limite de {0}° que tu as choisie.", _reglages.SeuilAlerte), ToolTipIcon.Warning);
        }

        private void SurveillerPoussiere(Instantane i)
        {
            // Un seul message toutes les deux semaines : la poussière n'est pas une urgence.
            if (_horloge == null || i.EnJeu || i.Poussiere.Avis != Poussiere.ANettoyer) return;
            var jour = (int)(DateTime.UtcNow - new DateTime(2026, 1, 1)).TotalDays;
            if (_reglages.AvisPoussiere > 0 && jour - _reglages.AvisPoussiere < 14) return;
            _reglages.AvisPoussiere = Math.Max(1, jour);
            Modifier();
            _horloge.ShowBalloonTip(8000, Langue.T("Ton PC a besoin d'un nettoyage"),
                Langue.F("Le processeur chauffe de {0}° de plus qu'au début, à charge égale.", Math.Round(i.Poussiere.Ecart)), ToolTipIcon.Info);
        }

        // --- installation ------------------------------------------------------------------

        private void LancerInstallation(bool avecWindows)
        {
            if (_demo) return;
            _bienvenue.EnCours();
            var fil = new Thread(() =>
            {
                string erreur = null;
                try
                {
                    Installation.Installer(avecWindows);
                    if (!Installation.InstallerPilote())
                        Journal.Ecrire("PawnIO absent après l'installation : Alizé le proposera sur l'accueil");
                    Process.Start(new ProcessStartInfo(Installation.Exe) { UseShellExecute = false, WorkingDirectory = Installation.Dossier });
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Installation", e);
                    erreur = e is IOException
                        ? Langue.T("Alizé est peut-être encore ouvert près de l'horloge. Ferme-le et réessaie.")
                        : Langue.F("Windows a refusé l'installation : {0}", e.Message);
                }

                Sur(() =>
                {
                    if (erreur == null) Close();
                    else _bienvenue.Echec(erreur);
                });
            }) { IsBackground = true };
            fil.SetApartmentState(ApartmentState.STA);
            fil.Start();
        }

        private void ReparerPilote()
        {
            _scene.Dire(Langue.T("Installation du pilote des capteurs..."));
            if (_demo) return;
            var fil = new Thread(() =>
            {
                bool ok = Installation.InstallerPilote();
                Sur(() =>
                {
                    if (!ok) _scene.Dire(Langue.T("Le pilote n'a pas pu s'installer. Redémarre le PC et réessaie."));
                    else Relancer(Systeme.CheminExe); // les capteurs s'ouvrent au démarrage : on relance l'appli
                });
            }) { IsBackground = true };
            fil.Start();
        }

        // --- petits détails de Windows ------------------------------------------------------

        /// <summary>Le fin bord que Windows 11 dessine autour de la fenêtre suit le fond.</summary>
        private void Bord()
        {
            if (!Systeme.Windows || !IsHandleCreated) return;
            try
            {
                int sombre = 1;
                DwmSetWindowAttribute(Handle, 20, ref sombre, 4);
                Color c = Theme.Transparent ? Theme.Hex(0x3A3D45) : _scene.CouleurDuHaut();
                int couleur = c.R | (c.G << 8) | (c.B << 16);
                DwmSetWindowAttribute(Handle, 34, ref couleur, 4);
                DwmSetWindowAttribute(Handle, 35, ref couleur, 4);
            }
            catch
            {
                // Vieux Windows : le bord garde sa couleur normale.
            }
        }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attribut, ref int valeur, int taille);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int quoi);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint avec, uint touche);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);

        // --- captures pour les essais ----------------------------------------------------------

        private bool Etat(string nom)
        {
            int i = Array.IndexOf(_args, "--etat");
            return i >= 0 && i + 1 < _args.Length && _args[i + 1] == nom;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bord();
            if (Vitre.Active) ControlerVitre();

            if (_installateur && _args.Contains("--mettre-a-jour")) LancerInstallation(Installation.DemarrerAvecWindows); // le clic a déjà eu lieu dans l'ancienne version
            if (!_demo || _installateur) return;
            if (Etat("sortie")) Annoncer(new Sortie { Version = "0.7" });
            int i = Array.IndexOf(_args, "--page");
            if (i < 0 || i + 1 >= _args.Length) return;
            switch (_args[i + 1])
            {
                case "ventilos": Ouvrir<PageVentilos>(); break;
                case "historique": Ouvrir<PageHistorique>(); break;
                case "reglages": Ouvrir<PageReglages>(); break;
                case "verification": Preparer(new DialogueVerification { Lancer = _moteur.Verifier, Arreter = _moteur.AnnulerVerification }); break;
                case "essai": DemanderTest(); break;
                case "retour": DemanderRetour(); break;
                case "frais": ChoisirFrais(true); break;
                case "jeux":
                    _dernier.Jeux = new List<JeuVu> { new JeuVu { Cle = "client-win64-shipping", Nom = "Wuthering Waves", Vu = 3 }, new JeuVu { Cle = "robloxplayerbeta", Nom = "Roblox", Vu = 2 }, new JeuVu { Cle = "valorant-win64-shipping", Nom = "VALORANT", Vu = 1 } };
                    ChoisirParJeu();
                    break;
                case "petite": var t = new Timer { Interval = 2500 }; t.Tick += (s, a) => { t.Stop(); PasserEnPetit(); }; t.Start(); break;
                case "chrono": Chronometrer(); break;
                case "avis": _scene.Dire(Langue.T("Diagnostic copié. Tu peux le coller dans un message.")); break;
                case "essai-fin":
                    var d = new DialogueEssai(_reglages.Portable) { Lancer = () => { }, Arreter = () => { }, Oublier = () => { } };
                    Preparer(d);
                    d.Finir(new EtatEssai { Verdict = Etat("chaud") ? Verdict.TropChaud : Verdict.Bon, Depart = 41, Max = Etat("chaud") ? 99 : _reglages.Portable ? 93 : 76, Secondes = 48, Mode = Mode.Equilibre, Portable = _reglages.Portable, Stable = Etat("chaud") ? 98 : 86,
                        Avant = Etat("avant") ? new EssaiGarde { Quand = "2026-12-12T18:00:00", Portable = _reglages.Portable, Mode = (int)Mode.Silencieux, Degres = 91 } : null });
                    break;
            }
        }

        /// <summary>Temps de dessin d'une image, pour vérifier que la fenêtre reste fluide.</summary>
        private void Chronometrer()
        {
            var t = new Timer { Interval = 3000 };
            t.Tick += (s, e) =>
            {
                t.Stop();
                Stopwatch h = Stopwatch.StartNew();
                for (int i = 0; i < 12; i++)
                {
                    ClientSize = new Size(1180 + 40 * i, 800 + 12 * i);
                    _scene.Refresh();
                }

                Console.WriteLine("redimensionnement : " + h.ElapsedMilliseconds / 12 + " ms par image");
                h.Restart();
                for (int i = 0; i < 40; i++) _scene.Refresh();
                Console.WriteLine("tout redessiner : " + h.ElapsedMilliseconds / 40f + " ms");
                h.Restart();
                for (int i = 0; i < 20; i++)
                {
                    _scene.Rafraichir();
                    _scene.Refresh();
                }

                Console.WriteLine("défilement : " + h.ElapsedMilliseconds / 20f + " ms");
            };
            t.Start();
        }

        private void Preparer(Dialogue d)
        {
            _scene.Ouvrir(d);
        }
    }

    /// <summary>
    /// Menus de Windows en sombre quand Windows l'est. Il n'y a pas de fonction officielle : ses propres applis passent par
    /// celle-ci. Si elle manque, le menu reste clair.
    /// </summary>
    internal static class MenuSombre
    {
        public static void Autoriser()
        {
            if (Systeme.Build < 18362) return;
            try
            {
                SetPreferredAppMode(1);
                FlushMenuThemes();
            }
            catch (Exception e)
            {
                Journal.Ecrire("Menu sombre", e);
            }
        }

        [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();
    }
}
