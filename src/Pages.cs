using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace Alize
{
    /// <summary>Marges communes à toutes les pages.</summary>
    internal abstract class PageCartes : Page
    {
        protected const int Marge = 24, Ecart = 12, Cote = 16, HautCarte = 10, Titre = 32;

        /// <summary>Début du contenu d'une carte, sous sa ligne de titre.</summary>
        protected static float Sous(RectangleF carte)
        {
            return carte.Y + D(HautCarte + Titre);
        }

        protected static RectangleF LigneTitre(RectangleF carte)
        {
            return new RectangleF(carte.X + D(Cote), carte.Y + D(HautCarte), carte.Width - 2 * D(Cote), D(Titre));
        }
    }

    // ------------------------------------------------------------------
    // Accueil
    // ------------------------------------------------------------------

    internal sealed class PageAccueil : PageCartes
    {
        private readonly Carte _principale, _notice, _cpu, _gpu, _ventilos, _reste;
        private readonly Libelle _nom, _etat, _detail;
        private readonly Segments _modes, _frais;
        private readonly Bouton _action;
        private readonly Libelle _texteNotice;
        private readonly Bouton _boutonNotice;
        private readonly Libelle _titreCpu, _modeleCpu, _tCpu, _infoCpu, _surtout;
        private readonly Libelle _titreGpu, _modeleGpu, _tGpu, _infoGpu, _memoire;
        private readonly Barre _barreMemoire;
        private readonly MiniGraphe _grapheCpu, _grapheGpu;
        private readonly Libelle _titreVentilos, _aucun, _titreReste, _aucunReste;
        private readonly Bouton _regler;
        private readonly ListeVentilos _liste;
        private readonly ListeTemperatures _temperatures, _batterie;
        private string _cle = "";
        private bool _portable;
        private Action _actionNotice;

        public bool PiloteAbsent;
        public Action<Mode> ModeDemande;
        public Action<bool> FraisDemande;
        public Action MettreAJour;
        public EtatMaj Maj = new EtatMaj();
        public Action Verifier, Tester, InstallerPilote, VoirVentilos, Diagnostic;

        public PageAccueil()
        {
            _principale = AjouterCarte(true);
            _notice = AjouterCarte();
            _notice.Visible = false;
            _cpu = AjouterCarte();
            _gpu = AjouterCarte();
            _ventilos = AjouterCarte();
            _reste = AjouterCarte();

            _nom = Ajouter(Libelle.Titre(Langue.T("Ton PC")));
            _etat = Ajouter(new Libelle(Langue.T("Lecture des capteurs"), 36, 600));
            _detail = Ajouter(Libelle.Second(Langue.T("Ça prend quelques secondes.")));
            _detail.Lignes = true;
            _modes = Ajouter(new Segments(Langue.T("BIOS"), Langue.T("Silencieux"), Langue.T("Équilibré"), Langue.T("Performance"), Langue.T("Perso")));
            _modes.Change = i => { if (ModeDemande != null) ModeDemande((Mode)i); };
            _frais = Ajouter(new Segments(Langue.T("Normal"), Langue.T("Frais")));
            _frais.Bulle = Langue.T("Frais : le processeur ne monte plus à fond. Il chauffe moins, et tu perds un peu de puissance.");
            _frais.Change = i => { if (FraisDemande != null) FraisDemande(i == 1); };
            _action = Ajouter(new Bouton(Langue.T("Tester le refroidissement"), Genre.Vif, 40, null));

            _texteNotice = Ajouter(new Libelle("", 15, 500) { Lignes = true });
            _boutonNotice = Ajouter(new Bouton(Langue.T("Installer le pilote"), Genre.Verre, 34, () => { if (_actionNotice != null) _actionNotice(); }));

            _titreCpu = Ajouter(Libelle.Titre(Langue.T("Processeur")));
            _modeleCpu = Ajouter(Libelle.Second("", 13));
            _modeleCpu.Horizontal = StringAlignment.Far;
            _tCpu = Ajouter(new Libelle("–", 36, 600));
            _infoCpu = Ajouter(Libelle.Second(""));
            _surtout = Ajouter(Libelle.Second(""));
            _grapheCpu = Ajouter(new MiniGraphe());

            _titreGpu = Ajouter(Libelle.Titre(Langue.T("Carte graphique")));
            _modeleGpu = Ajouter(Libelle.Second("", 13));
            _modeleGpu.Horizontal = StringAlignment.Far;
            _tGpu = Ajouter(new Libelle("–", 36, 600));
            _infoGpu = Ajouter(Libelle.Second(""));
            _grapheGpu = Ajouter(new MiniGraphe { Couleur = () => Theme.Gris });
            _memoire = Ajouter(Libelle.Second(""));
            _barreMemoire = Ajouter(new Barre { Couleur = () => Theme.Gris, Nom = Langue.T("Mémoire vidéo") });

            _titreVentilos = Ajouter(Libelle.Titre(Langue.T("Ventilos")));
            _regler = Ajouter(new Bouton(Langue.T("Régler"), Genre.Verre, 28, () => { if (VoirVentilos != null) VoirVentilos(); }));
            _batterie = Ajouter(new ListeTemperatures());
            _liste = Ajouter(new ListeVentilos());
            _aucun = Ajouter(Libelle.Second(""));
            _aucun.Lignes = true;

            _titreReste = Ajouter(Libelle.Titre(Langue.T("Carte mère et disques")));
            _temperatures = Ajouter(new ListeTemperatures());
            _aucunReste = Ajouter(Libelle.Second(Langue.T("Aucun capteur trouvé.")));
        }

        public override void Montrer(Instantane i)
        {
            bool piloteAbsent = PiloteAbsent, illisible = !i.Pret && i.Erreur != null;
            _portable = i.Portable;
            _modes.Visible = _regler.Visible = !_portable;
            Phrase(i);
            _modes.Choisi = (int)i.Mode;
            _modes.Actif = i.Pret && !piloteAbsent;
            _frais.Visible = _portable;
            _frais.Choisi = i.FraisVoulu ? 1 : 0;
            _frais.Actif = i.Pret;

            // Un seul bouton de couleur : ce qu'il y a de plus utile à faire maintenant.
            if (illisible) Proposer(Langue.T("Copier le diagnostic"), null, Diagnostic);
            else if (piloteAbsent) Proposer(Langue.T("Installer le pilote"), null, InstallerPilote);
            else if (i.Pret && i.Mesures.All(m => !m.Valeur.HasValue)) Proposer(Langue.T("Copier le diagnostic"), null, Diagnostic);
            else if (i.Verifie || _portable) Proposer(Langue.T("Tester le refroidissement"), Langue.T("Fait travailler le processeur à fond pendant trois minutes pour voir s'il reste assez frais."), Tester);
            else Proposer(Langue.T("Vérifier mes ventilos"), Langue.T("Cherche quels ventilos Alizé peut régler. Ça prend une minute."), Verifier);
            _action.Visible = i.Pret || illisible;

            Mesure cpu = i.Mesure(Famille.Processeur), gpu = i.Mesure(Famille.CarteGraphique), carte = i.Mesure(Famille.CarteMere);
            _modeleCpu.Texte = NomsCourts.Puce(i.Infos.Processeur);
            _modeleGpu.Texte = NomsCourts.Puce(i.Infos.CarteGraphique);
            Nombre(_tCpu, cpu, Famille.Processeur);
            Nombre(_tGpu, gpu, Famille.CarteGraphique);
            _infoCpu.Texte = cpu == null || !cpu.Valeur.HasValue ? (illisible ? Langue.T("Illisible") : i.Pret ? Langue.T("Pas de capteur") : "") : Charge(i.Details.ChargeCpu, i.Details.WattsCpu);
            _infoGpu.Texte = gpu == null || !gpu.Valeur.HasValue ? (illisible ? Langue.T("Illisible") : i.Pret ? Langue.T("Pas de capteur") : "") : Charge(i.Details.ChargeGpu, i.Details.WattsGpu);
            Surtout(i);
            _grapheCpu.Montrer(cpu == null ? new float[0] : cpu.Historique);
            _grapheGpu.Montrer(gpu == null ? new float[0] : gpu.Historique);
            bool memoire = i.Details.MemoireGpu.HasValue && i.Details.MemoireGpuTotale > 0;
            _memoire.Visible = _barreMemoire.Visible = memoire;
            if (memoire)
            {
                _memoire.Texte = Langue.F("Mémoire {0} sur {1} Go", Go(i.Details.MemoireGpu.Value), Go(i.Details.MemoireGpuTotale.Value));
                _barreMemoire.Part = i.Details.MemoireGpu.Value / i.Details.MemoireGpuTotale.Value;
                bool pleine = _barreMemoire.Part > 0.95f;
                _barreMemoire.Couleur = () => pleine ? Theme.Alerte : Theme.Gris;
            }

            _liste.Montrer(i.Ventilos);
            // Un portable garde ses ventilos pour lui : sa batterie est plus utile à voir.
            List<ListeTemperatures.Rang> batterie = Batterie(i.Batterie);
            _batterie.Montrer(batterie);
            _batterie.Visible = batterie.Count > 0;
            _titreVentilos.Texte = batterie.Count == 0 ? Langue.T("Ventilos") : i.Ventilos.Count == 0 ? Langue.T("Batterie") : Langue.T("Batterie et ventilos");
            _aucun.Visible = i.Ventilos.Count == 0 && batterie.Count == 0;
            _aucun.Texte = illisible ? Langue.T("Aucun ventilo lisible.")
                : !i.Pret ? Langue.T("Recherche en cours.")
                : piloteAbsent ? Langue.T("Il faut d'abord installer le pilote.")
                : _portable ? Langue.T("Le fabricant de ton portable s'en occupe.")
                : Langue.T("Aucun ventilo visible sur cette carte mère. Règle-les dans le BIOS.");

            var rangs = new List<ListeTemperatures.Rang>();
            if (carte != null && carte.Valeur.HasValue) rangs.Add(new ListeTemperatures.Rang { Nom = Langue.T("Carte mère"), Detail = "", Temperature = carte.Valeur, Famille = Famille.CarteMere });
            foreach (Disque d in i.Disques.Where(d => d.Temperature.HasValue || d.Vie.HasValue).OrderByDescending(d => d.Vie.HasValue).Take(6))
                rangs.Add(new ListeTemperatures.Rang { Nom = NomsCourts.Disque(d.Nom), Detail = d.Vie.HasValue ? Langue.F("{0} % de vie", Math.Round(d.Vie.Value)) : "", Temperature = d.Temperature, Famille = Famille.Stockage });
            _temperatures.Montrer(rangs);
            _temperatures.Visible = rangs.Count > 0;
            _aucunReste.Visible = rangs.Count == 0;

            Notice(i);
            string cle = _liste.Nombre + "|" + batterie.Count + "|" + rangs.Count + "|" + _notice.Visible + _portable + _texteNotice.Texte + "|" + _action.Texte + "|" + _detail.Texte.Length + "|" + _etat.Texte + "|" + memoire + _aucun.Texte;
            if (cle == _cle) return;
            _cle = cle;
            if (Scene != null && Scene.PageOuverte == this) Scene.Reorganiser();
        }

        private void Proposer(string texte, string bulle, Action clic)
        {
            _action.Texte = texte;
            _action.Bulle = bulle;
            _action.Clic = clic;
        }

        private static void Nombre(Libelle l, Mesure m, Famille f)
        {
            float? v = m == null ? null : m.Valeur;
            l.Texte = Francais.Degres(v);
            Color c = Theme.PourTemperature(v, f);
            l.Couleur = () => c;
        }

        private static string Go(float v)
        {
            return v >= 10 || Math.Abs(v - Math.Round(v)) < 0.05 ? Math.Round(v).ToString("0", Francais.Culture) : v.ToString("0.0", Francais.Culture);
        }

        private static string Charge(float? charge, float? watts)
        {
            var m = new List<string>();
            if (charge.HasValue) m.Add(Langue.F("Charge {0} %", Math.Round(charge.Value)));
            if (watts.HasValue) m.Add(Math.Round(watts.Value) + " W");
            return string.Join(", ", m.ToArray());
        }

        /// <summary>Le programme qui fait le plus travailler le processeur, et les suivants au survol.</summary>
        private void Surtout(Instantane i)
        {
            List<Gourmand> l = i.Gourmands.Where(g => g.Part >= 1).Take(3).ToList();
            bool voir = l.Count > 0 && l[0].Part >= 3 && i.Pret;
            _surtout.Texte = voir ? Langue.F("Surtout {0}", l[0].Nom) : "";
            _surtout.Bulle = voir ? Langue.T("Part du processeur") + "\n" + string.Join("\n", l.Select(g => g.Nom + Langue.T(" : ") + Math.Round(g.Part) + Langue.T(" %")).ToArray()) : null;
        }

        private static List<ListeTemperatures.Rang> Batterie(EtatBatterie b)
        {
            var l = new List<ListeTemperatures.Rang>();
            if (b == null) return l;
            if (b.Niveau.HasValue)
                l.Add(new ListeTemperatures.Rang
                {
                    Nom = Langue.T("Charge"), Valeur = Math.Round(b.Niveau.Value) + Langue.T(" %"), Alerte = !b.Branchee && b.Niveau <= 15,
                    Detail = b.EnCharge ? Langue.T("Se recharge") : b.Branchee ? Langue.T("Sur secteur") : b.Minutes.HasValue ? Langue.F("Encore {0}", Francais.Duree(b.Minutes.Value)) : Langue.T("Sans chargeur")
                });
            if (b.Capacite.HasValue)
                l.Add(new ListeTemperatures.Rang { Nom = Langue.T("Capacité"), Detail = Langue.T("par rapport au neuf"), Valeur = Math.Round(b.Capacite.Value) + Langue.T(" %"), Alerte = b.Capacite < 60 });
            return l;
        }

        private void Notice(Instantane i)
        {
            string texte = null, bouton = null;
            _actionNotice = null;
            if (i.Avertissement != null) texte = i.Avertissement;
            else if (i.Conflit != null && !i.Portable)
            {
                texte = Langue.F("Un autre logiciel règle déjà les ventilos : {0}. Désinstalle-le pour qu'Alizé puisse le faire.", Langue.T(i.Conflit));
                bouton = Langue.T("Voir les applications");
                _actionNotice = () => Systeme.Ouvrir("ms-settings:appsfeatures");
            }
            else if (Maj.Sortie != null)
            {
                texte = Maj.Avancement.HasValue ? Langue.F("Téléchargement d'Alizé {0} : {1} %", Maj.Sortie.Version, Maj.Avancement.Value)
                    : Maj.Erreur ?? Langue.F("Alizé {0} est sortie. Tes réglages seront gardés, et tu pourras revenir en arrière.", Maj.Sortie.Version);
                if (!Maj.Avancement.HasValue)
                {
                    bouton = Maj.Erreur == null ? Langue.T("Mettre à jour") : Langue.T("Réessayer");
                    _actionNotice = MettreAJour;
                }
            }

            _notice.Visible = _texteNotice.Visible = texte != null;
            _texteNotice.Texte = texte ?? "";
            _boutonNotice.Visible = bouton != null;
            if (bouton != null) _boutonNotice.Texte = bouton;
            bool souci = i.Avertissement != null || i.Conflit != null && !i.Portable || Maj.Erreur != null; // une nouvelle version n'est pas un problème
            _texteNotice.Couleur = () => souci ? Theme.Alerte : Theme.Texte;
        }

        private void Phrase(Instantane i)
        {
            if (i.Erreur != null)
            {
                _etat.Texte = Langue.T("Capteurs illisibles");
                _detail.Texte = i.Pret ? i.Erreur : Langue.T("Alizé n'arrive pas à les ouvrir. Envoie le diagnostic à la personne qui t'a donné l'appli.");
                return;
            }

            if (!i.Pret) return;
            if (PiloteAbsent)
            {
                _etat.Texte = Langue.T("Il manque le pilote");
                _detail.Texte = i.Portable ? Langue.T("PawnIO lit les capteurs. Sans lui, pas de température du processeur.") : Langue.T("PawnIO lit les capteurs. Sans lui, pas de température du processeur ni de réglage des ventilos.");
                return;
            }

            if (i.Mesures.All(m => !m.Valeur.HasValue))
            {
                _etat.Texte = Langue.T("Aucune température");
                _detail.Texte = Langue.T("Alizé ne trouve pas les capteurs de ce PC. Envoie le diagnostic à la personne qui t'a donné l'appli.");
                return;
            }

            Mesure pire = i.Mesures.Where(m => m.Valeur.HasValue).OrderByDescending(m => Theme.Niveau(m.Valeur, m.Famille) * 1000 + m.Valeur.Value).First();
            int niveau = Theme.Niveau(pire.Valeur, pire.Famille);

            // Une carte mère ou un disque un peu tiède ne mérite pas d'inquiéter.
            if (niveau == 2 && (pire.Famille == Famille.CarteMere || pire.Famille == Famille.Stockage)) niveau = 1;
            _etat.Texte = niveau == 0 ? Langue.T("Tout est frais") : niveau == 1 ? Langue.T("Tout va bien") : niveau == 2 ? Langue.T("Ça chauffe") : Langue.T("Trop chaud");
            _etat.Couleur = () => niveau == 3 ? Theme.Alerte : Theme.Texte;

            if (niveau == 3)
                _detail.Texte = Langue.F(i.Portable ? "{0} a trop chaud. Ferme tes jeux et pose ton portable sur une surface dure." : "{0} a trop chaud. Ferme tes jeux et vérifie que les ventilos tournent.",
                    Langue.T(pire.Famille == Famille.Processeur ? "Le processeur" : pire.Famille == Famille.CarteGraphique ? "La carte graphique" : pire.Famille == Famille.CarteMere ? "La carte mère" : "Un disque"));
            else if (i.FraisRefuse) _detail.Texte = Langue.T("Windows refuse le mode Frais sur ce PC. Rien n'a changé.");
            else if (i.FraisActif && i.FraisSansEffet) _detail.Texte = Langue.T("Le mode Frais est là, mais ton processeur monte quand même. Le logiciel du fabricant garde sans doute la main.");
            else if (i.Portable && i.FraisParJeu) _detail.Texte = i.FraisActif ? Langue.F("Mode Frais pour {0}, avec un peu de puissance en moins.", NomJeu(i)) : Langue.F("Mode Normal pour {0}.", NomJeu(i));
            else if (i.FraisActif) _detail.Texte = Langue.T("Ton processeur chauffe moins, avec un peu de puissance en moins.");
            else if (i.Portable) _detail.Texte = Langue.T("Alizé surveille les températures. Le fabricant règle les ventilos.");
            else if (i.Raison == Raison.Jeu) _detail.Texte = Langue.F("Mode {0} le temps de ta partie.", Francais.NomMode(i.ModeEffectif));
            else if (i.Raison == Raison.CeJeu) _detail.Texte = Langue.F("Mode {0} pour {1}.", Francais.NomMode(i.ModeEffectif), NomJeu(i));
            else if (i.Raison == Raison.Nuit) _detail.Texte = Langue.T("Mode Silencieux pour la nuit.");
            else _detail.Texte = Expliquer(i.Mode);
        }

        private static string NomJeu(Instantane i)
        {
            return i.NomJeu.Length > 26 ? i.NomJeu.Substring(0, 25) + "…" : i.NomJeu;
        }

        private static string Expliquer(Mode m)
        {
            switch (m)
            {
                case Mode.Silencieux: return Langue.T("Le moins de bruit possible. Ça accélère seulement si ça chauffe.");
                case Mode.Equilibre: return Langue.T("Un bon compromis entre le bruit et la fraîcheur.");
                case Mode.Performance: return Langue.T("Les ventilos vont plus vite pour rester au frais en jeu.");
                case Mode.Perso: return Langue.T("Les ventilos suivent ton réglage.");
                default: return Langue.T("La carte mère choisit la vitesse. Alizé regarde sans rien toucher.");
            }
        }

        public override float Disposer(float largeur)
        {
            float x = D(Marge), l = largeur - 2 * x, y = 0;
            bool etroit = l < D(720);

            // Carte principale. Le ventilateur se voit toujours en entier : à côté des boutons quand il y a la place, sinon au-dessus.
            // Quand le choix du mode et le bouton ne tiennent plus côte à côte, ils passent l'un sous l'autre.
            Segments choix = _portable ? _frais : _modes;
            float place = l - 2 * D(Cote), voulu = choix.LargeurIdeale(24), serre = choix.LargeurIdeale(16), grand = D(224);
            float cote = place - _action.Largeur - D(12) - ImageVentilo.LargeurPour(grand) - D(36);
            bool dessous = serre <= cote;
            if (voulu > cote && dessous) voulu = cote;
            bool empile = voulu + D(12) + _action.Largeur > place;
            _principale.Zone = new RectangleF(x, y, l, D(empile ? 298 : 248));
            RectangleF c = _principale.Zone;
            float yb = c.Bottom - D(16) - D(44), gauche = c.X + D(Cote);
            float basImage = dessous ? c.Bottom - D(12) : yb - D(empile ? 54 + 10 : 10), hDetail = D(70), wDetail = D(280);
            while (wDetail < D(400) && _detail.HauteurPour(wDetail) > hDetail) wDetail += D(20); // le texte d'abord, le ventilateur prend ce qui reste
            float titre = Math.Max(wDetail + D(20), Mesurer(_etat.Texte, 36, 600) + D(20));
            _principale.Image = ImageVentilo.Cadrer(new RectangleF(gauche + titre, c.Y + D(12), Math.Max(0, place - titre - D(8)), basImage - c.Y - D(12)));
            float texte = Math.Min(D(400), _principale.Image.X - D(20) - gauche);
            _nom.Zone = LigneTitre(c);
            _etat.Zone = new RectangleF(gauche, Sous(c) + D(12), place, D(46));
            _detail.Zone = new RectangleF(gauche, Sous(c) + D(66), texte, hDetail);
            if (empile)
            {
                _action.AGauche(gauche, yb + D(2));
                yb -= D(54);
            }
            else if (dessous) _action.AGauche(gauche + voulu + D(12), yb + D(2));
            else _action.ADroite(c.Right - D(Cote), yb + D(2));
            choix.Zone = new RectangleF(gauche, yb, Math.Min(place, voulu), D(44));
            y = c.Bottom + D(Ecart);

            if (_notice.Visible)
            {
                float lb = _boutonNotice.Visible ? _boutonNotice.Largeur + D(16) : 0;
                float lt = l - 2 * D(Cote) - lb, ht = _texteNotice.HauteurPour(lt), h = Math.Max(D(58), ht + D(28));
                _notice.Zone = new RectangleF(x, y, l, h);
                _texteNotice.Zone = new RectangleF(x + D(Cote), y + (h - ht) / 2, lt, ht + D(4));
                _boutonNotice.ADroite(x + l - D(Cote), y + (h - D(34)) / 2);
                y += h + D(Ecart);
            }

            // Processeur et carte graphique
            float demi = etroit ? l : (l - D(Ecart)) / 2;
            float hc = D(176);
            _cpu.Zone = new RectangleF(x, y, demi, hc);
            Placer(_cpu.Zone, _titreCpu, _modeleCpu, _tCpu, _infoCpu, _grapheCpu, _surtout, null);
            if (etroit) y += hc + D(Ecart);
            _gpu.Zone = new RectangleF(etroit ? x : x + demi + D(Ecart), y, demi, hc);
            Placer(_gpu.Zone, _titreGpu, _modeleGpu, _tGpu, _infoGpu, _grapheGpu, _memoire, _barreMemoire);
            y += hc + D(Ecart);

            // Ventilos, puis carte mère et disques
            float lv = demi, lr = etroit ? l : l - lv - D(Ecart);
            float ligne = D(ListeVentilos.Ligne);
            float texteAucun = _aucun.Visible ? Math.Max(ligne, _aucun.HauteurPour(lv - 2 * D(Cote)) + D(10)) : 0;
            float hv = D(HautCarte + Titre + 10) + Math.Max(texteAucun, (_batterie.Nombre + _liste.Nombre) * ligne);
            float hr = D(HautCarte + Titre + 10) + Math.Max(1, _temperatures.Nombre) * ligne;
            if (!etroit) hv = hr = Math.Max(hv, hr);
            _ventilos.Zone = new RectangleF(x, y, lv, hv);
            _titreVentilos.Zone = LigneTitre(_ventilos.Zone);
            _regler.ADroite(_ventilos.Zone.Right - D(Cote), _ventilos.Zone.Y + D(HautCarte + 2));
            _batterie.Zone = new RectangleF(x + D(Cote), Sous(_ventilos.Zone), lv - 2 * D(Cote), _batterie.Nombre * ligne);
            _liste.Zone = new RectangleF(x + D(Cote), Sous(_ventilos.Zone) + _batterie.Nombre * ligne, lv - 2 * D(Cote), _liste.Nombre * ligne);
            _aucun.Zone = new RectangleF(x + D(Cote), Sous(_ventilos.Zone) + D(6), lv - 2 * D(Cote), texteAucun);
            if (etroit) y += hv + D(Ecart);
            _reste.Zone = new RectangleF(etroit ? x : x + lv + D(Ecart), y, lr, hr);
            _titreReste.Zone = LigneTitre(_reste.Zone);
            _temperatures.Zone = new RectangleF(_reste.Zone.X + D(Cote), Sous(_reste.Zone), lr - 2 * D(Cote), Math.Max(1, _temperatures.Nombre) * ligne);
            _aucunReste.Zone = new RectangleF(_reste.Zone.X + D(Cote), Sous(_reste.Zone), lr - 2 * D(Cote), ligne);
            return y + hr;
        }

        private static void Placer(RectangleF c, Libelle titre, Libelle modele, Libelle nombre, Libelle info, MiniGraphe graphe, Libelle memoire, Barre barre)
        {
            RectangleF t = LigneTitre(c);
            titre.Zone = new RectangleF(t.X, t.Y, D(150), t.Height);
            modele.Zone = new RectangleF(t.X + D(150), t.Y, t.Width - D(150), t.Height);
            float y = Sous(c) + D(6), gauche = D(188);
            nombre.Zone = new RectangleF(t.X, y, gauche, D(46));
            info.Zone = new RectangleF(t.X, y + D(48), gauche, D(22));
            graphe.Zone = new RectangleF(t.X + gauche + D(14), y + D(4), t.Width - gauche - D(14), c.Bottom - D(16) - y - D(4));
            if (memoire == null) return;
            memoire.Zone = new RectangleF(t.X, y + D(74), gauche + D(12), D(22));
            if (barre != null) barre.Zone = new RectangleF(t.X, y + D(101), gauche - D(40), D(8));
        }
    }

    // ------------------------------------------------------------------
    // Ventilos
    // ------------------------------------------------------------------

    internal sealed class PageVentilos : PageCartes
    {
        private sealed class Ligne
        {
            public ReglageVentilo Ventilo;
            public Bouton Nom, Source, Reperer;
            public Interrupteur Gere;
            public Libelle Muet;
        }

        private readonly Reglages _r;
        private readonly Carte _mes, _courbe, _auto;
        private readonly List<Ligne> _lignes = new List<Ligne>();
        private readonly Libelle _titreMes, _aucun, _enteteNom, _enteteSource, _enteteGere;
        private readonly Bouton _verifier, _verifierVif;
        private readonly Libelle _titreCourbe;
        private readonly Segments _cible;
        private readonly Bouton _cibleListe; // remplace les segments quand il y a trop de ventilos
        private int _choisi;                 // 0 : tous, sinon le rang du ventilo
        private readonly Interrupteur _aPart;
        private readonly Segments _facon;    // simple : une vitesse ; avancé : une courbe
        private readonly Reglette _fixe;
        private readonly Libelle _note;
        private readonly ListeVentilos _vitesses; // ce que donne le réglage simple, en tours par minute
        private int _derniereFixe = 50;      // retrouvée quand on repasse de avancé à simple
        private readonly EditeurCourbe _editeur;
        private readonly Bouton _utiliser, _depart;
        private readonly Libelle _titreAuto, _texteDe, _texteA;
        private readonly Interrupteur _jeu, _nuit;
        private readonly Bouton _modeJeu, _parJeu, _debut, _fin;
        private readonly Reglette _mini;
        private readonly Carte _carte;       // carte graphique : cachée quand ses ventilos ne se règlent pas
        private readonly Libelle _titreCarte, _toursCarte, _noteCarte;
        private readonly Interrupteur _enMarche;
        private readonly Reglette _vitesseCarte;
        private bool _carteReglable, _carteRefuse;
        private Mode _mode;

        public Action Modifie, Verifier, UtiliserPerso, ParJeu;
        public Action<string> Reperer;

        public PageVentilos(Reglages r)
        {
            _r = r;
            _mes = AjouterCarte();
            _carte = AjouterCarte();
            _courbe = AjouterCarte();
            _auto = AjouterCarte();

            _titreMes = Ajouter(Libelle.Titre(Langue.T("Mes ventilos")));
            _verifier = Ajouter(new Bouton(Langue.T("Refaire la vérification"), Genre.Verre, 28, () => Verifier()) { Bulle = Langue.T("À faire si tu as ajouté, enlevé ou rebranché un ventilo.") });
            _verifierVif = Ajouter(new Bouton(Langue.T("Vérifier mes ventilos"), Genre.Vif, 40, () => Verifier()));
            _aucun = Ajouter(Libelle.Second(Langue.T("Alizé ne sait pas encore lesquels il peut régler.")));
            _enteteNom = Ajouter(Libelle.Second(Langue.T("Nom"), 13));
            _enteteSource = Ajouter(Libelle.Second(Langue.T("Suit la température"), 13));
            _enteteGere = Ajouter(Libelle.Second(Langue.T("Réglé par Alizé"), 13));
            _enteteGere.Horizontal = StringAlignment.Far;

            _titreCarte = Ajouter(Libelle.Titre(Langue.T("Carte graphique")));
            _toursCarte = Ajouter(Libelle.Second(""));
            _toursCarte.Horizontal = StringAlignment.Far;
            _enMarche = Ajouter(new Interrupteur(Langue.T("Toujours en marche"), Langue.T("Coupé : la carte décide seule, et arrête ses ventilos quand elle est froide."), v =>
            {
                _r.GraphiqueEnMarche = v;
                Modifie();
                MontrerCarte();
            }));
            _vitesseCarte = Ajouter(new Reglette(Langue.T("Vitesse au repos"), (int)Courbes.Plancher, 100, 5, Langue.T(" %"), Langue.T("Sous 30 %, un ventilo peut caler : Alizé ne descend pas plus bas."), v => { _r.VitesseGraphique = v; Modifie(); }));
            _noteCarte = Ajouter(Libelle.Second("", 13));
            _noteCarte.Lignes = true;
            _noteCarte.Couleur = () => _carteRefuse && _r.GraphiqueEnMarche ? Theme.Alerte : Theme.Secondaire;

            _titreCourbe = Ajouter(Libelle.Titre(Langue.T("Mode Perso")));
            _cible = Ajouter(new Segments(Langue.T("Tous")));
            _cible.Change = Viser;
            _cibleListe = Ajouter(new Bouton(Langue.T("Tous"), Genre.Verre, 34, () => Scene.OuvrirChoix(_cibleListe, NomsCibles(), _choisi, Viser)) { Fleche = true });
            _editeur = Ajouter(new EditeurCourbe());
            _editeur.Bulle = null;
            _editeur.Change = CourbeModifiee;
            _aPart = Ajouter(new Interrupteur(Langue.T("Son propre réglage"), Langue.T("Sans ça, ce ventilo suit le même réglage que les autres."), AnnulerOuCreerCourbe));
            _facon = Ajouter(new Segments(Langue.T("Simple"), Langue.T("Avancé")));
            _facon.Bulle = Langue.T("Simple : une seule vitesse. Avancé : une courbe qui suit la température.");
            _facon.Change = i => Fixer(i == 0 ? _derniereFixe : 0);
            _fixe = Ajouter(new Reglette(Langue.T("Vitesse"), (int)Courbes.Plancher, 100, 5, Langue.T(" %"), Langue.T("Sous 30 %, un ventilo peut caler : Alizé ne descend pas plus bas."), Fixer));
            _note = Ajouter(Libelle.Second(Langue.F("Toujours la même vitesse. Au-dessus de {0}°, Alizé accélère pour protéger le PC.", (int)Courbes.FinFixe), 13));
            _note.Lignes = true;
            _vitesses = Ajouter(new ListeVentilos());
            _utiliser = Ajouter(new Bouton(Langue.T("Utiliser ma courbe"), Genre.Vif, 34, () => UtiliserPerso()));
            _depart = Ajouter(new Bouton(Langue.T("Remettre la courbe de départ"), Genre.Verre, 34, () => CourbeModifiee(Courbes.Assainir(null))));

            _titreAuto = Ajouter(Libelle.Titre(Langue.T("Automatique")));
            _jeu = Ajouter(new Interrupteur(Langue.T("Quand je joue"), Langue.T("Change de mode quand un jeu prend tout l'écran, puis revient à ton choix."), v => { _r.ModeJeu = v; Modifie(); Etats(); }));
            _modeJeu = Ajouter(new Bouton("", Genre.Verre, 34, ChoisirModeJeu) { Fleche = true });
            _parJeu = Ajouter(new Bouton(Langue.T("Un mode par jeu"), Genre.Verre, 34, () => ParJeu()) { Bulle = Langue.T("Choisis un mode pour un jeu précis : il passe avant les autres.") });
            _nuit = Ajouter(new Interrupteur(Langue.T("La nuit"), Langue.T("Passe en Silencieux entre ces deux heures."), v => { _r.ModeNuit = v; Modifie(); Etats(); }));
            _texteDe = Ajouter(Libelle.Second(Langue.T("De")));
            _texteDe.Couleur = () => _debut.Actif ? Theme.Secondaire : Theme.Eteint;
            _debut = Ajouter(new Bouton("", Genre.Verre, 34, () => ChoisirHeure(_debut, _r.NuitDebut, h => _r.NuitDebut = h)) { Fleche = true });
            _texteA = Ajouter(Libelle.Second(Langue.T("à")));
            _texteA.Couleur = _texteDe.Couleur;
            _fin = Ajouter(new Bouton("", Genre.Verre, 34, () => ChoisirHeure(_fin, _r.NuitFin, h => _r.NuitFin = h)) { Fleche = true });
            _mini = Ajouter(new Reglette(Langue.T("Vitesse minimale"), (int)Courbes.Plancher, 60, 5, Langue.T(" %"), Langue.T("Les modes automatiques et la courbe ne descendent pas en dessous."), v => { _r.VitesseMini = v; Modifie(); }));
        }

        public override void Ouvrir()
        {
            Construire();
            _jeu.Poser(_r.ModeJeu);
            _nuit.Poser(_r.ModeNuit);
            _mini.Nombre = _r.VitesseMini;
            _enMarche.Poser(_r.GraphiqueEnMarche);
            _vitesseCarte.Nombre = _r.VitesseGraphique;
            MontrerCarte();
            Etats();
            MontrerCourbe();
        }

        private void Etats()
        {
            _modeJeu.Texte = Francais.NomMode((Mode)_r.ModeEnJeu);
            _modeJeu.Nom = Langue.F("Mode en jeu : {0}", _modeJeu.Texte);
            _modeJeu.Actif = _r.ModeJeu;
            _debut.Texte = Francais.Heure(_r.NuitDebut);
            _debut.Nom = Langue.F("Début de la nuit : {0}", _debut.Texte);
            _fin.Texte = Francais.Heure(_r.NuitFin);
            _fin.Nom = Langue.F("Fin de la nuit : {0}", _fin.Texte);
            _debut.Actif = _fin.Actif = _r.ModeNuit;
            bool reglables = _r.Ventilos.Any(v => v.Repond);
            _jeu.Actif = _parJeu.Actif = _nuit.Actif = _mini.Actif = reglables;
            if (!reglables) _modeJeu.Actif = _debut.Actif = _fin.Actif = false;
            if (Scene != null) Scene.Reorganiser();
        }

        private void MontrerCarte()
        {
            _carte.Visible = _carteReglable;
            foreach (Element e in new Element[] { _titreCarte, _toursCarte, _enMarche, _vitesseCarte, _noteCarte }) e.Visible = _carteReglable;
            _vitesseCarte.Actif = _r.GraphiqueEnMarche;
            _noteCarte.Texte = !_r.GraphiqueEnMarche ? Langue.T("Au repos, ta carte arrête ses ventilos exprès, pour le silence.")
                : _carteRefuse ? Langue.T("Ils n'obéissent pas, la carte a repris la main. Change la vitesse pour réessayer.")
                : Langue.T("Quand la carte chauffe, Alizé accélère tout seul.");
        }

        private void ChoisirModeJeu()
        {
            Mode[] modes = { Mode.Equilibre, Mode.Performance, Mode.Perso };
            Scene.OuvrirChoix(_modeJeu, modes.Select(Francais.NomMode).ToArray(), Array.IndexOf(modes, (Mode)_r.ModeEnJeu), i =>
            {
                _r.ModeEnJeu = (int)modes[i];
                Modifie();
                Etats();
            });
        }

        private void ChoisirHeure(Bouton b, int heure, Action<int> suite)
        {
            // Une heure sur deux suffit pour la nuit, et la liste tient à l'écran.
            int[] heures = b == _debut ? new[] { 19, 20, 21, 22, 23, 0, 1, 2 } : new[] { 5, 6, 7, 8, 9, 10, 11, 12 };
            Scene.OuvrirChoix(b, heures.Select(Francais.Heure).ToArray(), Array.IndexOf(heures, heure), i =>
            {
                suite(heures[i]);
                Modifie();
                Etats();
            });
        }

        private void Construire()
        {
            foreach (Ligne l in _lignes)
                foreach (Element e in new Element[] { l.Nom, l.Source, l.Reperer, l.Gere, l.Muet })
                    if (e != null) Elements.Remove(e);
            _lignes.Clear();

            foreach (ReglageVentilo v in _r.Ventilos)
            {
                ReglageVentilo vent = v;
                var l = new Ligne { Ventilo = v };
                l.Nom = Ajouter(new Bouton(v.Nom, Genre.Verre, 34, null) { Gauche = true, Bulle = Langue.T("Clique pour changer le nom.") });
                l.Nom.Clic = () => Scene.Editer(l.Nom, vent.Nom, t =>
                {
                    vent.Nom = l.Nom.Texte = t;
                    Modifie();
                    MettreCibles();
                    Scene.Reorganiser();
                });
                if (v.Repond)
                {
                    l.Source = Ajouter(new Bouton(Francais.NomSource((Source)v.Source), Genre.Verre, 34, null)
                    {
                        Fleche = true, Bulle = Langue.T("« Le plus chaud » suit celui des deux, processeur ou carte graphique, qui chauffe le plus.")
                    });
                    l.Source.Clic = () => Scene.OuvrirChoix(l.Source, new[] { Source.PlusChaud, Source.Processeur, Source.CarteGraphique }.Select(Francais.NomSource).ToArray(), vent.Source, i =>
                    {
                        vent.Source = i;
                        l.Source.Texte = Francais.NomSource((Source)i);
                        Modifie();
                    });
                    l.Reperer = Ajouter(new Bouton(Langue.T("Repérer"), Genre.Verre, 34, () => Reperer(vent.Id)) { Bulle = Langue.T("Il tourne à fond quelques secondes, pour le reconnaître à l'oreille.") });
                    l.Gere = Ajouter(new Interrupteur("", Langue.T("Coupé : le BIOS s'en occupe."), o => { vent.Gere = o; Modifie(); }) { Nom = Langue.F("{0} réglé par Alizé", v.Nom) });
                    l.Gere.Poser(v.Gere);
                }
                else
                {
                    l.Muet = Ajouter(Libelle.Second(Langue.T("Il ne répond pas, le BIOS s'en occupe.")));
                }

                _lignes.Add(l);
            }

            MettreCibles();
        }

        private string[] NomsCibles()
        {
            return new[] { Langue.T("Tous") }.Concat(_r.Ventilos.Where(v => v.Repond).Select(v => v.Nom)).ToArray();
        }

        private void MettreCibles()
        {
            string[] noms = NomsCibles();
            if (_choisi >= noms.Length) _choisi = 0;
            _cible.Noms = noms;
            _cible.Choisi = _choisi;
            _cibleListe.Texte = noms[_choisi];
            _cibleListe.Nom = Langue.F("Courbe de : {0}", noms[_choisi]);
        }

        private void Viser(int i)
        {
            _choisi = i;
            MettreCibles();
            MontrerCourbe();
        }

        private ReglageVentilo Cible
        {
            get { return _choisi <= 0 ? null : _r.Ventilos.Where(v => v.Repond).ElementAtOrDefault(_choisi - 1); }
        }

        private void MontrerCourbe()
        {
            ReglageVentilo v = Cible;
            bool aPart = v != null && v.CourbeAPart && v.Courbe != null;
            _aPart.Visible = v != null;
            _aPart.Poser(aPart);
            MontrerFacon();
            if (Scene != null) Scene.Reorganiser();
        }

        /// <summary>Vitesse fixe du ventilo visé, ou de tous. Zéro : il suit une courbe.</summary>
        private int FixeVisee
        {
            get
            {
                ReglageVentilo v = Cible;
                return v != null && v.CourbeAPart && v.Courbe != null ? v.Fixe : _r.Fixe;
            }
        }

        private void MontrerFacon()
        {
            ReglageVentilo v = Cible;
            bool aPart = v != null && v.CourbeAPart && v.Courbe != null, libre = v == null || aPart;
            int fixe = FixeVisee;
            if (fixe > 0) _derniereFixe = fixe;
            _facon.Choisi = fixe > 0 ? 0 : 1;
            _facon.Actif = _fixe.Actif = _depart.Actif = libre;
            _fixe.Visible = _note.Visible = _vitesses.Visible = fixe > 0;
            _depart.Visible = _editeur.Visible = fixe <= 0;
            if (fixe > 0) _fixe.Nombre = fixe;
            _editeur.Actif = libre;
            _editeur.Points = aPart ? v.Courbe : _r.CourbePerso;
            _utiliser.Actif = _mode != Mode.Perso && _r.Ventilos.Any(x => x.Repond);
            _utiliser.Texte = fixe > 0
                ? _mode == Mode.Perso ? Langue.T("Vitesse utilisée") : Langue.T("Utiliser cette vitesse")
                : _mode == Mode.Perso ? Langue.T("Courbe utilisée") : Langue.T("Utiliser ma courbe");
        }

        private void Fixer(int pourcent)
        {
            bool change = pourcent > 0 != FixeVisee > 0;
            ReglageVentilo v = Cible;
            if (v == null) _r.Fixe = pourcent;
            else if (v.CourbeAPart && v.Courbe != null) v.Fixe = pourcent;
            else return;
            Modifie();
            MontrerFacon();
            if (change && Scene != null) Scene.Reorganiser();
        }

        private void AnnulerOuCreerCourbe(bool oui)
        {
            ReglageVentilo v = Cible;
            if (v == null) return;
            v.CourbeAPart = oui;
            if (oui && v.Courbe == null)
            {
                v.Courbe = _r.CourbePerso.Select(p => new PointCourbe(p.T, p.P)).ToList();
                v.Fixe = _r.Fixe;
            }

            Modifie();
            MontrerFacon();
            if (Scene != null) Scene.Reorganiser();
        }

        private void CourbeModifiee(List<PointCourbe> c)
        {
            ReglageVentilo v = Cible;
            if (v == null) _r.CourbePerso = c;
            else if (v.CourbeAPart) v.Courbe = c;
            _editeur.Points = c;
            Modifie();
        }

        public override void Montrer(Instantane i)
        {
            VueVentilo carte = i.Ventilos.FirstOrDefault(k => k.Graphique);
            _toursCarte.Texte = carte == null ? "" : carte.Tours > 0 ? Francais.Tours(carte.Tours) : Langue.T("Au repos");
            if (_carteReglable != i.GraphiqueReglable || _carteRefuse != i.GraphiqueRefuse)
            {
                _carteReglable = i.GraphiqueReglable;
                _carteRefuse = i.GraphiqueRefuse;
                MontrerCarte();
                if (Scene != null && Scene.PageOuverte == this) Scene.Reorganiser();
            }

            int avant = _vitesses.Nombre;
            _vitesses.Montrer(i.Ventilos.Where(k => k.Etat != EtatVentilo.Carte && _r.Ventilos.Any(m => m.Id == k.Id && m.Repond)).ToList());
            if (_mode != i.Mode || avant != _vitesses.Nombre)
            {
                _mode = i.Mode;
                MontrerFacon();
                if (Scene != null && Scene.PageOuverte == this) Scene.Reorganiser();
            }

            Mesure cpu = i.Mesure(Famille.Processeur), gpu = i.Mesure(Famille.CarteGraphique);
            float? c = cpu == null ? null : cpu.Valeur, g = gpu == null ? null : gpu.Valeur;
            ReglageVentilo v = Cible;
            _editeur.Temperature = v != null && v.Source == (int)Source.Processeur ? c : v != null && v.Source == (int)Source.CarteGraphique ? g ?? c
                : !c.HasValue ? g : !g.HasValue ? c : Math.Max(c.Value, g.Value);
        }

        public override float Disposer(float largeur)
        {
            float x = D(Marge), l = largeur - 2 * x, y = 0;
            bool etroit = l < D(720);

            // Mes ventilos
            bool vide = _lignes.Count == 0;
            _verifierVif.Visible = _aucun.Visible = vide;
            _verifier.Visible = _enteteNom.Visible = !vide;
            _enteteSource.Visible = _enteteGere.Visible = _lignes.Any(k => k.Source != null);
            float yl = D(HautCarte + Titre + 4), gx = x + D(Cote), droite = x + l - D(Cote);
            _titreMes.Zone = LigneTitre(new RectangleF(x, y, l, 1));
            _verifier.ADroite(droite, y + D(HautCarte + 2));
            if (vide)
            {
                _aucun.Zone = new RectangleF(gx, y + yl, l - 2 * D(Cote), D(26));
                _verifierVif.AGauche(gx, y + yl + D(38));
                yl += D(38 + 40 + 16);
            }
            else
            {
                float lg = D(40), lr = _lignes.Where(k => k.Reperer != null).Select(k => k.Reperer.Largeur).DefaultIfEmpty(0).Max(), ls = D(etroit ? 160 : 230);
                float espace = D(etroit ? 10 : 12), ln = Math.Max(D(120), Math.Min(D(380), l - 2 * D(Cote) - lg - lr - ls - 4 * espace));
                float xs = gx + ln + espace, xr = xs + ls + espace;
                _enteteNom.Zone = new RectangleF(gx + D(2), y + yl, ln, D(20));
                _enteteSource.Zone = new RectangleF(xs + D(2), y + yl, ls, D(20));
                _enteteGere.Zone = new RectangleF(droite - D(180), y + yl, D(180), D(20));
                yl += D(26);
                foreach (Ligne k in _lignes)
                {
                    k.Nom.Zone = new RectangleF(gx, y + yl, ln, D(34));
                    if (k.Muet != null) k.Muet.Zone = new RectangleF(xs, y + yl, droite - xs, D(34));
                    else
                    {
                        k.Source.Zone = new RectangleF(xs, y + yl, ls, D(34));
                        k.Reperer.Zone = new RectangleF(xr, y + yl, lr, D(34));
                        k.Gere.Zone = new RectangleF(droite - lg, y + yl, lg, D(34));
                    }

                    yl += D(44);
                }

                yl += D(6);
            }

            _mes.Zone = new RectangleF(x, y, l, yl);
            y += yl + D(Ecart);

            // Carte graphique : l'interrupteur et son explication à gauche, la vitesse à droite
            if (_carteReglable)
            {
                _titreCarte.Zone = new RectangleF(gx, y + D(HautCarte), D(200), D(Titre));
                _toursCarte.Zone = new RectangleF(droite - D(160), y + D(HautCarte), D(160), D(Titre));
                float yg = y + D(HautCarte + Titre + 4), lm = etroit ? l - 2 * D(Cote) : (l - 2 * D(Cote) - D(40)) / 2;
                _enMarche.Zone = new RectangleF(gx, yg, lm, D(34));
                _noteCarte.Zone = new RectangleF(gx, yg + D(36), lm, D(38));
                _vitesseCarte.Zone = new RectangleF(etroit ? gx : gx + lm + D(40), etroit ? yg + D(80) : yg + D(4), lm, D(54));
                float hg = yg - y + D(etroit ? 80 + 54 : 74) + D(12);
                _carte.Zone = new RectangleF(x, y, l, hg);
                y += hg + D(Ecart);
            }

            // Courbe et réglages automatiques
            float lc = etroit ? l : (float)Math.Round((l - D(Ecart)) * 0.64f), la = etroit ? l : l - lc - D(Ecart);
            float hc = D(HautCarte + Titre + 10) + D(256) + D(14) + D(40) + D(16);
            float reste = lc - 2 * D(Cote) - D(130);
            _titreCourbe.Zone = LigneTitre(new RectangleF(x, y, lc, 1));
            bool plusieurs = _cible.Noms.Length > 1, segments = _cible.LargeurIdeale(26) <= reste;
            _cible.Visible = plusieurs && segments;
            _cibleListe.Visible = plusieurs && !segments;
            _cible.Zone = new RectangleF(x + lc - D(Cote) - _cible.LargeurIdeale(26), y + D(HautCarte - 1), _cible.LargeurIdeale(26), D(34));
            float ll = Math.Min(reste, Math.Max(_cibleListe.Largeur, D(180)));
            _cibleListe.Zone = new RectangleF(x + lc - D(Cote) - ll, y + D(HautCarte - 1), ll, D(34));
            float ligneAPart = _aPart.Visible ? D(38) : 0;
            _aPart.Zone = new RectangleF(x + D(Cote), y + D(HautCarte + Titre + 6), lc - 2 * D(Cote), D(34));

            float yf = y + D(HautCarte + Titre + 8) + ligneAPart, li = lc - 2 * D(Cote);
            _facon.Zone = new RectangleF(x + D(Cote), yf, _facon.LargeurIdeale(30), D(34));

            // Avancé : le graphique. Simple : une barre, et la vitesse réelle de chaque ventilo dessous.
            _editeur.Zone = new RectangleF(x + D(Cote) - D(4), yf + D(46), li + D(4), D(256));
            _fixe.Zone = new RectangleF(x + D(Cote), yf + D(52), li, D(54));
            _note.Zone = new RectangleF(x + D(Cote), yf + D(112), li, _note.HauteurPour(li) + D(2));
            _vitesses.Zone = new RectangleF(x + D(Cote), _note.Zone.Bottom + D(12), li, _vitesses.Nombre * D(ListeVentilos.Ligne));
            float yb = (_fixe.Visible ? _vitesses.Zone.Bottom : _editeur.Zone.Bottom) + D(14);
            hc = yb - y + D(40) + D(16);
            float suite = _utiliser.AGauche(x + D(Cote), yb + D(3));
            if (!_depart.Visible || suite + D(10) + _depart.Largeur <= x + lc - D(Cote)) _depart.AGauche(suite + D(10), yb + D(3));
            else
            {
                _depart.AGauche(x + D(Cote), yb + D(48));
                hc += D(46);
            }


            float ya = etroit ? y + hc + D(Ecart) : y, xa = etroit ? x : x + lc + D(Ecart);
            float ix = xa + D(Cote), il = la - 2 * D(Cote);
            _titreAuto.Zone = LigneTitre(new RectangleF(xa, ya, la, 1));
            float yi = ya + D(HautCarte + Titre + 6);
            _jeu.Zone = new RectangleF(ix, yi, il, D(34));
            yi += D(40);
            _modeJeu.Zone = new RectangleF(ix, yi, Math.Min(il, D(200)), D(34));
            yi += D(42);
            _parJeu.AGauche(ix, yi);
            yi += D(54);
            _nuit.Zone = new RectangleF(ix, yi, il, D(34));
            yi += D(40);
            float lh = Math.Max(D(84), Math.Max(_debut.Largeur, _fin.Largeur)), xh = ix;
            _texteDe.Zone = new RectangleF(xh, yi, _texteDe.Largeur, D(34));
            xh = _texteDe.Zone.Right + D(7);
            _debut.Zone = new RectangleF(xh, yi, lh, D(34));
            xh += lh + D(8);
            if (xh + _texteA.Largeur + D(8) + lh > ix + il)
            {
                // Carte étroite : l'heure de fin passe dessous.
                xh = _debut.Zone.X - D(7) - _texteA.Largeur;
                yi += D(40);
            }

            _texteA.Zone = new RectangleF(xh, yi, _texteA.Largeur, D(34));
            _fin.Zone = new RectangleF(_texteA.Zone.Right + D(_texteA.Zone.X < _debut.Zone.X ? 7 : 8), yi, lh, D(34));
            yi += D(58);
            _mini.Zone = new RectangleF(ix, yi, il, D(54));
            yi += D(54) + D(18);

            float ha = etroit ? yi - ya : Math.Max(hc, yi - ya);
            if (!etroit) hc = ha;
            _courbe.Zone = new RectangleF(x, y, lc, hc);
            _auto.Zone = new RectangleF(xa, ya, la, ha);
            return ya + ha;
        }
    }

    // ------------------------------------------------------------------
    // Historique
    // ------------------------------------------------------------------

    internal sealed class PageHistorique : PageCartes
    {
        private static readonly int[] Durees = { 60, 1440, 7 * 1440 };
        private readonly Historique _historique;
        private readonly Carte _temperatures, _partie, _poussiere;
        private readonly Libelle _titre, _titrePartie, _jeu, _chaud, _detailPartie, _titrePoussiere, _avis, _detailPoussiere;
        private readonly Segments _duree;
        private readonly Bouton[] _sujets;
        private readonly GrapheHistorique _graphe;
        private readonly Bouton _copier, _nettoye;
        private readonly Barre _jours;
        private int _principal;
        private DateTime _prochain = DateTime.MinValue;
        private Bilan _bilan;
        private string _cle = "";

        public Action Nettoye;
        public Action<string> Copier;

        public PageHistorique(Historique h)
        {
            _historique = h;
            _temperatures = AjouterCarte();
            _partie = AjouterCarte();
            _poussiere = AjouterCarte();

            _titre = Ajouter(Libelle.Titre(Langue.T("Températures")));
            _duree = Ajouter(new Segments(Langue.T("1 heure"), Langue.T("24 heures"), Langue.T("7 jours")));
            _duree.Change = i => { _duree.Choisi = i; Tracer(); };
            _graphe = Ajouter(new GrapheHistorique());
            _sujets = GrapheHistorique.Noms.Select((n, i) => Ajouter(new Bouton(Langue.T(n), i == 0 ? Genre.Choisi : Genre.Verre, 28, () => Choisir(i)) { Exclusif = true })).ToArray();

            _titrePartie = Ajouter(Libelle.Titre(Langue.T("Dernière partie")));
            _copier = Ajouter(new Bouton(Langue.T("Copier"), Genre.Verre, 28, () => { if (_bilan != null) Copier(Texte(_bilan)); }) { Bulle = Langue.T("Copie le bilan pour l'envoyer à quelqu'un.") });
            _jeu = Ajouter(Libelle.Second("", 15));
            _chaud = Ajouter(new Libelle("", 36, 600));
            _detailPartie = Ajouter(Libelle.Second(Langue.T("Joue au moins cinq minutes en plein écran, et le bilan s'affichera ici.")));
            _detailPartie.Lignes = true;

            _titrePoussiere = Ajouter(Libelle.Titre(Langue.T("Poussière")));
            _nettoye = Ajouter(new Bouton(Langue.T("J'ai nettoyé"), Genre.Verre, 28, () => Nettoye()) { Bulle = Langue.T("La comparaison repart de zéro.") });
            _avis = Ajouter(new Libelle(Langue.T("Pas encore sûr"), 26, 600));
            _detailPoussiere = Ajouter(Libelle.Second(""));
            _detailPoussiere.Lignes = true;
            _jours = Ajouter(new Barre { Nom = Langue.T("Jours de mesure") });
        }

        private void Choisir(int i)
        {
            _principal = i;
            for (int k = 0; k < _sujets.Length; k++) _sujets[k].Genre = k == i ? Genre.Choisi : Genre.Verre;
            Tracer();
        }

        public override void Ouvrir()
        {
            Tracer();
        }

        private void Tracer()
        {
            DateTime maintenant = DateTime.UtcNow;
            _prochain = maintenant.AddSeconds(20);
            int minutes = Durees[_duree.Choisi];
            int colonnes = minutes == 60 ? 60 : minutes == 1440 ? 144 : 168;
            _graphe.Montrer(_historique.Resumer(maintenant, minutes, colonnes), _principal, maintenant, minutes);
        }

        public override void Montrer(Instantane i)
        {
            if (Scene != null && Scene.PageOuverte == this && DateTime.UtcNow >= _prochain) Tracer();
            _bilan = i.DernierePartie;
            _copier.Visible = _chaud.Visible = _jeu.Visible = _bilan != null;
            if (_bilan != null)
            {
                bool cpu = _bilan.CpuMax >= _bilan.GpuMax;
                _jeu.Texte = _bilan.Nom + ", " + Francais.Duree(_bilan.Minutes);
                _chaud.Texte = Francais.Degres(Math.Max(_bilan.CpuMax, _bilan.GpuMax));
                float max = Math.Max(_bilan.CpuMax, _bilan.GpuMax);
                _chaud.Couleur = () => max >= (Theme.Portable ? 98 : 87) ? Theme.Alerte : Theme.Texte;
                float autre = cpu ? _bilan.GpuMax : _bilan.CpuMax;
                _detailPartie.Texte = Langue.T(cpu ? "Au plus chaud, côté processeur." : "Au plus chaud, côté carte graphique.") + "\n" +
                                      Langue.F(cpu ? "Carte graphique : {0} au maximum." : "Processeur : {0} au maximum.", Francais.Degres(autre)) + "\n" +
                                      (_bilan.MinutesChaudes < 0.5 ? Langue.F("Jamais au-dessus de {0}°.", _bilan.SeuilChaud) : Langue.F("{0} au-dessus de {1}°.", Francais.Duree(_bilan.MinutesChaudes), _bilan.SeuilChaud));
            }

            EtatPoussiere p = i.Poussiere;
            int total = 2 * SuiviPoussiere.JoursParPeriode;
            _jours.Visible = p.Avis == Poussiere.PasEncoreSur && !p.TropVariable;
            _jours.Part = 1 - p.JoursManquants / (float)total;
            _nettoye.Actif = p.JoursManquants < total;
            switch (p.Avis)
            {
                case Poussiere.Propre:
                    _avis.Texte = Langue.T("Rien à signaler");
                    _detailPoussiere.Texte = Langue.T("Ton PC refroidit aussi bien qu'au début.");
                    break;
                case Poussiere.ASurveiller:
                    _avis.Texte = Langue.T("À surveiller");
                    _detailPoussiere.Texte = Langue.F("Le processeur chauffe de {0}° de plus qu'au début, à charge égale.", Math.Round(p.Ecart));
                    break;
                case Poussiere.ANettoyer:
                    _avis.Texte = Langue.T("À nettoyer");
                    _detailPoussiere.Texte = Langue.F(i.Portable
                        ? "Le processeur chauffe de {0}° de plus qu'au début. Éteins le PC, débranche-le et souffle de l'air sec dans les grilles."
                        : "Le processeur chauffe de {0}° de plus qu'au début. Éteins le PC, débranche-le et dépoussière les ventilos et les filtres.", Math.Round(p.Ecart));
                    break;
                default:
                    _avis.Texte = Langue.T("Pas encore sûr");
                    _detailPoussiere.Texte = p.TropVariable
                        ? Langue.T("Les mesures changent trop d'un jour à l'autre. Ça se précisera avec le temps.")
                        : Langue.F(p.JoursManquants > 1 ? "Alizé compare les températures d'une semaine à l'autre. Il manque {0} jours de mesures." : "Alizé compare les températures d'une semaine à l'autre. Il manque un jour de mesures.", p.JoursManquants);
                    break;
            }

            _avis.Couleur = () => p.Avis == Poussiere.ANettoyer ? Theme.Alerte : Theme.Texte;
            string cle = (_bilan != null) + _detailPartie.Texte + _detailPoussiere.Texte;
            if (cle == _cle) return;
            _cle = cle;
            if (Scene != null && Scene.PageOuverte == this) Scene.Reorganiser();
        }

        public static string Texte(Bilan b)
        {
            return b.Nom + ", " + Francais.Duree(b.Minutes) + "\n" +
                   Langue.F("Processeur : {0} au maximum, {1} en moyenne", Francais.Degres(b.CpuMax), Francais.Degres(b.CpuMoyen)) + "\n" +
                   Langue.F("Carte graphique : {0} au maximum, {1} en moyenne", Francais.Degres(b.GpuMax), Francais.Degres(b.GpuMoyen)) + "\n" +
                   Langue.F("Au-dessus de {0}° : {1}", b.SeuilChaud, b.MinutesChaudes < 0.5 ? Langue.T("jamais") : Francais.Duree(b.MinutesChaudes)) + "\n" +
                   (b.VentilosMoyen > 0 ? Langue.F("Ventilos : {0} % en moyenne", Math.Round(b.VentilosMoyen)) + "\n" : "") +
                   Langue.T("Mesuré avec Alizé");
        }

        public override float Disposer(float largeur)
        {
            float x = D(Marge), l = largeur - 2 * x, y = 0;
            bool etroit = l < D(720);
            float hg = D(300), ld = _duree.LargeurIdeale(26);
            float h = D(HautCarte + Titre + 14) + hg + D(12) + D(28) + D(16);
            _titre.Zone = LigneTitre(new RectangleF(x, y, l, 1));
            _duree.Zone = new RectangleF(x + l - D(Cote) - ld, y + D(HautCarte - 1), ld, D(34));
            _graphe.Zone = new RectangleF(x + D(Cote) - D(4), y + D(HautCarte + Titre + 14), l - 2 * D(Cote) + D(4), hg);
            float xs = x + D(Cote), ys = _graphe.Zone.Bottom + D(12);
            foreach (Bouton b in _sujets)
            {
                if (xs + b.Largeur > x + l - D(Cote))
                {
                    xs = x + D(Cote);
                    ys += D(36);
                    h += D(36);
                }

                xs = b.AGauche(xs, ys) + D(8);
            }

            _temperatures.Zone = new RectangleF(x, y, l, h);
            y += h + D(Ecart);

            float demi = etroit ? l : (l - D(Ecart)) / 2, i = demi - 2 * D(Cote);
            float y1 = y + D(HautCarte + Titre + 4);
            _titrePartie.Zone = LigneTitre(new RectangleF(x, y, demi, 1));
            _copier.ADroite(x + demi - D(Cote), y + D(HautCarte + 2));
            float gx = x + D(Cote), hp;
            if (_bilan == null)
            {
                float ht = _detailPartie.HauteurPour(i);
                _detailPartie.Zone = new RectangleF(gx, y1 + D(4), i, ht);
                hp = _detailPartie.Zone.Bottom - y + D(18);
            }
            else
            {
                _jeu.Zone = new RectangleF(gx, y1, i, D(24));
                _chaud.Zone = new RectangleF(gx, y1 + D(26), D(130), D(48));
                float ht = _detailPartie.HauteurPour(i);
                _detailPartie.Zone = new RectangleF(gx, y1 + D(78), i, ht);
                hp = _detailPartie.Zone.Bottom - y + D(18);
            }

            float yp = etroit ? y + hp + D(Ecart) : y, xp = etroit ? x : x + demi + D(Ecart), gp = xp + D(Cote);
            float y2 = yp + D(HautCarte + Titre + 4);
            _titrePoussiere.Zone = LigneTitre(new RectangleF(xp, yp, demi, 1));
            _nettoye.ADroite(xp + demi - D(Cote), yp + D(HautCarte + 2));
            _avis.Zone = new RectangleF(gp, y2 + D(2), i, D(36));
            float hd = _detailPoussiere.HauteurPour(i);
            _detailPoussiere.Zone = new RectangleF(gp, y2 + D(44), i, hd);
            _jours.Zone = new RectangleF(gp, _detailPoussiere.Zone.Bottom + D(12), Math.Min(i, D(260)), D(8));
            float hq = (_jours.Visible ? _jours.Zone.Bottom : _detailPoussiere.Zone.Bottom) - yp + D(18);
            if (!etroit) hp = hq = Math.Max(hp, hq);
            _partie.Zone = new RectangleF(x, y, demi, hp);
            _poussiere.Zone = new RectangleF(xp, yp, demi, hq);
            return yp + hq;
        }
    }

    // ------------------------------------------------------------------
    // Réglages
    // ------------------------------------------------------------------

    internal sealed class PageReglages : PageCartes
    {
        private readonly Reglages _r;
        private readonly bool _demo;
        private readonly Carte _apparence, _quotidien, _enJeu, _sauvegarde, _aide;
        private readonly Libelle _t1, _t2, _t3, _t4, _t5, _texteCapteur, _version, _raccourci, _texteType, _texteLangue, _texteTheme, _texteFond, _texteTaille;
        private readonly Segments _theme, _type, _langue, _fond, _taille;
        private readonly ChoixCouleur _couleur;
        private readonly Interrupteur _demarrage, _horloge, _alerte, _affichage, _sons, _maj;
        private readonly Reglette _seuil;
        private readonly ChoixCoin _coin;
        private readonly Bouton _exporter, _importer, _revenir, _diagnostic, _journal, _licences, _chercher, _capteur, _parJeu;
        private Instantane _dernier;

        public Action<bool> TypeChange;
        public Action<string> LangueChange;
        public Action Modifie, ThemeChange, Exporter, Importer, Revenir, Diagnostic, AffichageChange, ParJeu, ChercherMaintenant;

        public bool EstPris { get; private set; }

        /// <summary>Un autre logiciel utilise déjà Ctrl + Maj + F9.</summary>
        public bool RaccourciPris
        {
            set
            {
                EstPris = value;
                _raccourci.Texte = value
                    ? Langue.T("Le raccourci Ctrl + Maj + F9 est déjà pris par un autre logiciel.")
                    : Langue.T("Ctrl + Maj + F9 pour les montrer ou les cacher. À éviter avec un anti-triche strict.");
            }
        }

        public PageReglages(Reglages r, bool demo)
        {
            _r = r;
            _demo = demo;
            _apparence = AjouterCarte();
            _quotidien = AjouterCarte();
            _enJeu = AjouterCarte();
            _sauvegarde = AjouterCarte();
            _aide = AjouterCarte();

            _t1 = Ajouter(Libelle.Titre(Langue.T("Apparence")));
            _texteTheme = Ajouter(new Libelle(Langue.T("Thème"), 15, 500));
            _theme = Ajouter(new Segments(Langue.T("Transparent"), Langue.T("Classique")));
            _theme.Change = i =>
            {
                _theme.Choisi = i;
                _r.Theme = i == 1 ? "classique" : "transparent";
                VerreRefuse = false;
                Modifie();
                ThemeChange();
            };
            _texteFond = Ajouter(new Libelle(Langue.T("Type de fond"), 15, 500));
            _fond = Ajouter(new Segments(Langue.T("Net"), Langue.T("Flouté")));
            _fond.Change = i =>
            {
                _fond.Choisi = i;
                _r.FondFloute = i == 1;
                Modifie();
                ThemeChange();
            };
            _texteTaille = Ajouter(new Libelle(Langue.T("Taille de l'interface"), 15, 500));
            _taille = Ajouter(new Segments("90 %", "100 %", "110 %", "120 %"));
            _taille.Change = i =>
            {
                _taille.Choisi = i;
                _r.Taille = 90 + 10 * i;
                Modifie();
                ThemeChange();
            };
            _couleur = Ajouter(new ChoixCouleur());
            _couleur.Change = i =>
            {
                _r.Couleur = i;
                Modifie();
                ThemeChange();
            };

            // Chaque langue s'écrit dans la sienne, pour la retrouver si on s'est trompé.
            _texteLangue = Ajouter(new Libelle(Langue.T("Langue"), 15, 500));
            _langue = Ajouter(new Segments("Français", "English"));
            _langue.Change = i => LangueChange(i == 1 ? "en" : "fr");

            _t2 = Ajouter(Libelle.Titre(Langue.T("Au quotidien")));
            _texteType = Ajouter(new Libelle(Langue.T("Type de PC"), 15, 500));
            _texteType.Bulle = Langue.T("Sur un portable, le fabricant règle les ventilos : Alizé ne les touche pas et accepte des températures plus hautes.");
            _type = Ajouter(new Segments(Langue.T("Tour"), Langue.T("Portable")));
            _type.Bulle = _texteType.Bulle;
            _type.Change = i => TypeChange(i == 1);
            _demarrage = Ajouter(new Interrupteur(Langue.T("Démarrer avec Windows"), Langue.T("Alizé se lance tout seul, sans rien demander."), v =>
            {
                if (!_demo) DemarrageAuto.Regler(v, MontrerDemarrage);
            }));
            _horloge = Ajouter(new Interrupteur(Langue.T("Rester près de l'horloge"), _r.Portable ? Langue.T("Quand tu fermes la fenêtre, Alizé continue de surveiller les températures.") : Langue.T("Quand tu fermes la fenêtre, Alizé continue de régler les ventilos."), v => { _r.ResterPresHorloge = v; Modifie(); }));
            _sons = Ajouter(new Interrupteur(Langue.T("Sons"), Langue.T("Un petit son quand tu cliques. L'alerte de température passe toujours."), v =>
            {
                _r.Sons = Sons.Actifs = v;
                Modifie();
            }));
            _alerte = Ajouter(new Interrupteur(Langue.T("Me prévenir si ça chauffe"), Langue.T("Un message de Windows s'affiche."), v =>
            {
                _r.Alerte = v;
                _seuil.Actif = v;
                Modifie();
            }));
            _seuil = Ajouter(new Reglette(Langue.T("À partir de"), 60, 100, 1, "°", null, v => { _r.SeuilAlerte = v; Modifie(); }));

            _t3 = Ajouter(Libelle.Titre(Langue.T("Pendant le jeu")));
            _affichage = Ajouter(new Interrupteur(Langue.T("Voir les températures"), Langue.T("Une petite vitre reste au-dessus du jeu, s'il est en plein écran fenêtré."), v =>
            {
                _r.AffichageJeu = v;
                _coin.Actif = v;
                Modifie();
                AffichageChange();
            }));
            _coin = Ajouter(new ChoixCoin());
            _coin.Change = c => { _r.CoinAffichage = c; Modifie(); AffichageChange(); };
            _raccourci = Ajouter(Libelle.Second(""));
            _raccourci.Lignes = true;
            RaccourciPris = false;
            _parJeu = Ajouter(new Bouton(Langue.T("Un mode par jeu"), Genre.Verre, 34, () => ParJeu()) { Visible = r.Portable, Bulle = Langue.T("Normal ou Frais pour un jeu précis : ce choix passe avant celui de l'accueil.") });

            _t4 = Ajouter(Libelle.Titre(Langue.T("Sauvegarde")));
            _exporter = Ajouter(new Bouton(Langue.T("Enregistrer mes réglages"), Genre.Verre, 34, () => Exporter()) { Bulle = Langue.T("Un petit fichier à garder, ou à donner pour un autre PC.") });
            _importer = Ajouter(new Bouton(Langue.T("Charger des réglages"), Genre.Verre, 34, () => Importer()));
            _revenir = Ajouter(new Bouton(Langue.T("Revenir à la version d'avant"), Genre.Verre, 34, () => Revenir()));

            _t5 = Ajouter(Libelle.Titre(Langue.T("Aide")));
            _version = Ajouter(Libelle.Second(Langue.F("Version {0}", Programme.Version), 13));
            _version.Horizontal = StringAlignment.Far;
            _diagnostic = Ajouter(new Bouton(Langue.T("Copier le diagnostic"), Genre.Vif, 34, () => Diagnostic()) { Bulle = Langue.T("Un résumé des capteurs, à coller dans un message si quelque chose ne va pas.") });
            _journal = Ajouter(new Bouton(Langue.T("Ouvrir le journal"), Genre.Verre, 34, () =>
            {
                if (!File.Exists(Dossiers.Journal)) Journal.Ecrire("Rien à signaler pour l'instant");
                Systeme.Ouvrir(Dossiers.Journal);
            }));
            _licences = Ajouter(new Bouton(Langue.T("Lire les licences"), Genre.Verre, 34, () => Systeme.Ouvrir(Path.Combine(Installation.Dossier, "LICENCES.txt")))
            {
                Bulle = Langue.T("Alizé utilise LibreHardwareMonitor, le pilote PawnIO et la police Onest. Il n'envoie aucune donnée sur Internet.")
            });
            _maj = Ajouter(new Interrupteur(Langue.T("Chercher les nouvelles versions"), Langue.T("À son ouverture, puis une fois par jour, Alizé demande à GitHub s'il existe une version plus récente. Rien ne s'installe sans ton clic."), v => { _r.ChercherMaj = v; Modifie(); }) { Visible = MiseAJour.Possible || demo });
            _chercher = Ajouter(new Bouton(Langue.T("Chercher maintenant"), Genre.Verre, 34, () => ChercherMaintenant()) { Visible = _maj.Visible });
            _texteCapteur = Ajouter(new Libelle(Langue.T("Capteur de la carte mère"), 15, 500));
            _capteur = Ajouter(new Bouton(Langue.T("Aucun"), Genre.Verre, 34, ChoisirCapteur) { Fleche = true, Bulle = Langue.T("Choisis lequel afficher si la température te paraît bizarre.") });
        }

        public override void Ouvrir()
        {
            _theme.Choisi = _r.Theme == "classique" ? 1 : 0;
            _fond.Choisi = _r.FondFloute ? 1 : 0;
            _taille.Choisi = (_r.Taille - 90) / 10;
            _sons.Poser(_r.Sons);
            Expliquer();
            _type.Choisi = _r.Portable ? 1 : 0;
            _langue.Choisi = Langue.Anglais ? 1 : 0;
            bool? demarre = _demo ? true : DemarrageAuto.Connu;
            _demarrage.Actif = demarre != null; // grisé tant que Windows n'a pas répondu
            _demarrage.Poser(demarre == true);
            if (!_demo) DemarrageAuto.Demander(MontrerDemarrage);
            _horloge.Poser(_r.ResterPresHorloge);
            _alerte.Poser(_r.Alerte);
            _maj.Poser(_r.ChercherMaj);
            _seuil.Nombre = _r.SeuilAlerte;
            _seuil.Actif = _r.Alerte;
            _affichage.Poser(_r.AffichageJeu);
            _coin.Coin = _r.CoinAffichage;
            _coin.Actif = _r.AffichageJeu;
            string avant = _demo ? "0.1" : Installation.VersionPrecedente();
            _revenir.Actif = avant != null;
            _revenir.Texte = avant == null ? Langue.T("Pas d'ancienne version") : Langue.F("Revenir à la version {0}", avant);
            if (_dernier != null) Montrer(_dernier);
        }

        public void Recherche(bool enCours)
        {
            _chercher.Texte = enCours ? Langue.T("Recherche…") : Langue.T("Chercher maintenant");
            _chercher.Actif = !enCours;
            if (Scene != null && Scene.PageOuverte == this) Scene.Reorganiser();
        }

        /// <summary>La réponse de Windows arrive d'un autre fil : on la montre depuis celui de l'interface.</summary>
        private void MontrerDemarrage(bool oui)
        {
            Scene s = Scene;
            if (s == null || s.IsDisposed || !s.IsHandleCreated) return;
            try
            {
                s.BeginInvoke(new Action(() =>
                {
                    _demarrage.Actif = true;
                    _demarrage.Oui = DemarrageAuto.Connu ?? oui; // un clic plus récent garde la priorité
                }));
            }
            catch (InvalidOperationException)
            {
                // La fenêtre vient de se fermer.
            }
        }

        /// <summary>Ce Windows n'a pas su rendre la fenêtre transparente : l'appli est passée au thème Classique.</summary>
        public bool VerreRefuse
        {
            get { return _verreRefuse; }
            set
            {
                _verreRefuse = value;
                Expliquer();
            }
        }

        private bool _verreRefuse;

        /// <summary>Un réglage grisé dit toujours pourquoi.</summary>
        private void Expliquer()
        {
            bool transparent = _r.Theme != "classique";
            _fond.Actif = transparent && !_verreRefuse;
            _theme.Bulle = transparent && _verreRefuse
                ? Langue.T("Ce Windows ne sait pas rendre la fenêtre transparente. Le thème Classique le remplace.")
                : Langue.T("Transparent : on voit ton Bureau derrière. Classique : un fond dans ta couleur.");
            _fond.Bulle = !_fond.Actif ? Langue.T("Seulement avec le thème Transparent.")
                : _r.FondFloute && !Vitre.PeutFlouter ? Langue.T("Windows a coupé ses effets de transparence : le fond reste net.")
                : null;
        }

        private static string Decrire(CapteurTemp t)
        {
            return (Langue.Anglais ? t.Nom.Replace("Temperature #", "Sensor ") : t.Nom.Replace("Temperature #", "Capteur ").Replace("System #", "Système ").Replace("System", "Système")) + Langue.T(" : ") + Francais.Degres(t.Valeur);
        }

        private void ChoisirCapteur()
        {
            if (_dernier == null || _dernier.CapteursCarteMere.Count == 0) return;
            List<CapteurTemp> c = _dernier.CapteursCarteMere.Take(12).ToList();
            Scene.OuvrirChoix(_capteur, c.Select(Decrire).ToArray(), c.FindIndex(t => t.Id == _dernier.CapteurCarteMere), i =>
            {
                _r.CapteurCarteMere = c[i].Id;
                _capteur.Texte = Decrire(c[i]);
                Modifie();
            });
        }

        public override void Montrer(Instantane i)
        {
            _dernier = i;
            CapteurTemp c = i.CapteursCarteMere.FirstOrDefault(t => t.Id == i.CapteurCarteMere);
            _capteur.Actif = c != null;
            _capteur.Texte = c == null ? Langue.T("Aucun") : Decrire(c);
        }

        public override float Disposer(float largeur)
        {
            float x = D(Marge), l = largeur - 2 * x;
            bool etroit = l < D(720);
            float col = etroit ? l : (l - D(Ecart)) / 2, i = col - 2 * D(Cote);
            float xd = etroit ? x : x + col + D(Ecart), y = 0;

            // Colonne de gauche : ce que fait Alizé. Le nom d'un réglage est toujours au-dessus de son choix.
            float gx = x + D(Cote);
            _t2.Zone = LigneTitre(new RectangleF(x, y, col, 1));
            float yi = Sous(gx, y + D(HautCarte + Titre + 4), i, _texteType, _type) + D(10);
            foreach (Interrupteur k in new[] { _demarrage, _horloge, _sons, _alerte })
            {
                k.Zone = new RectangleF(gx, yi, i, D(36));
                yi += D(40);
            }

            _seuil.Zone = new RectangleF(gx, yi + D(2), i, D(54));
            yi += D(56) + D(20);
            // Les deux cartes du haut finissent au même niveau, donc celles d'en dessous commencent au même niveau.
            float apparence = D(HautCarte + Titre + 4) + 4 * (D(26) + D(34)) + 3 * D(14) + D(18);
            if (!etroit) yi = Math.Max(yi, apparence);
            _quotidien.Zone = new RectangleF(x, y, col, yi - y);
            y = yi + D(Ecart);

            _t3.Zone = LigneTitre(new RectangleF(x, y, col, 1));
            yi = y + D(HautCarte + Titre + 4);
            _affichage.Zone = new RectangleF(gx, yi, i, D(40));
            yi += D(50);
            float le = Math.Min(i, D(300)), he = (float)Math.Round(le * 9 / 16); // un petit écran, à la forme d'un vrai
            _coin.Zone = new RectangleF(gx, yi, le, he);
            _raccourci.Zone = new RectangleF(gx, yi + he + D(12), i, _raccourci.HauteurPour(i) + D(2));
            yi = _raccourci.Zone.Bottom + D(_parJeu.Visible ? 14 : 18);
            if (_parJeu.Visible)
            {
                _parJeu.AGauche(gx, yi);
                yi += D(34) + D(18);
            }

            float hautJeu = y, gauche = yi;

            // Colonne de droite : l'apparence, la sauvegarde, l'aide
            y = etroit ? gauche + D(Ecart) : 0;
            gx = xd + D(Cote);
            _t1.Zone = LigneTitre(new RectangleF(xd, y, col, 1));
            yi = y + D(HautCarte + Titre + 4);
            float lc = D(44); // la colonne des couleurs, au bord droit
            yi = Sous(gx, yi, i - lc - D(8), _texteTheme, _theme) + D(14);
            yi = Sous(gx, yi, i - lc - D(8), _texteFond, _fond) + D(14);
            yi = Sous(gx, yi, i - lc - D(8), _texteTaille, _taille) + D(14);
            yi = Sous(gx, yi, i - lc - D(8), _texteLangue, _langue);
            // Le premier rond est en face du premier choix, le dernier en face du dernier.
            float yc = _theme.Zone.Y + _theme.Zone.Height / 2 - D(20);
            _couleur.Zone = new RectangleF(gx + i - lc + D(6), yc, lc, _langue.Zone.Y + _langue.Zone.Height / 2 + D(20) - yc);
            yi = etroit ? yi + D(18) : _quotidien.Zone.Bottom;
            _apparence.Zone = new RectangleF(xd, y, col, yi - y);
            y = yi + D(Ecart);

            _t4.Zone = LigneTitre(new RectangleF(xd, y, col, 1));
            yi = Ranger(gx, y + D(HautCarte + Titre + 6), i, 34, _exporter, _importer, _revenir) + D(18);
            _sauvegarde.Zone = new RectangleF(xd, y, col, yi - y);
            y = yi + D(Ecart);

            _t5.Zone = LigneTitre(new RectangleF(xd, y, col, 1));
            _version.Zone = _t5.Zone;
            yi = Ranger(gx, y + D(HautCarte + Titre + 6), i, 34, _diagnostic, _journal, _licences) + D(12);
            if (_maj.Visible)
            {
                _maj.Zone = new RectangleF(gx, yi, i, D(36));
                _chercher.AGauche(gx, yi + D(42));
                yi += D(42 + 34 + 16);
            }

            _texteCapteur.Zone = new RectangleF(gx, yi, i, D(22));
            _capteur.Zone = new RectangleF(gx, yi + D(26), Math.Min(i, D(230)), D(34));
            yi += D(26);
            yi += D(34) + D(18);

            // Les deux colonnes finissent au même niveau.
            float bas = etroit ? yi : Math.Max(gauche, yi);
            _enJeu.Zone = new RectangleF(x, hautJeu, col, (etroit ? gauche : bas) - hautJeu);
            _aide.Zone = new RectangleF(xd, y, col, bas - y);
            return bas;
        }

        /// <summary>Pose le nom d'un réglage, puis son choix juste en dessous. Renvoie le bas.</summary>
        private static float Sous(float x, float y, float largeur, Libelle nom, Segments choix)
        {
            nom.Zone = new RectangleF(x, y, largeur, D(22));
            choix.Zone = new RectangleF(x, y + D(26), Math.Min(largeur, Math.Max(choix.LargeurIdeale(26), D(260))), D(34));
            return choix.Zone.Bottom;
        }

        /// <summary>Pose des boutons à la suite, et passe à la ligne quand il n'y a plus de place.</summary>
        private static float Ranger(float x, float y, float largeur, int haut, params Bouton[] boutons)
        {
            float cx = x, ligne = D(haut);
            foreach (Bouton b in boutons)
            {
                if (cx > x && cx + b.Largeur > x + largeur)
                {
                    cx = x;
                    y += ligne + D(10);
                    ligne = D(b.Haut);
                }

                cx = b.AGauche(cx, y + (ligne - D(b.Haut)) / 2) + D(8);
            }

            return y + ligne;
        }
    }
}
