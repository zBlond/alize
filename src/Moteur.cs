using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Alize
{
    /// <summary>
    /// Fait tourner la lecture des capteurs et le réglage des ventilos sur son propre fil,
    /// pour que l'interface ne se fige jamais.
    /// </summary>
    internal sealed class Moteur
    {
        private const int Memoire = 120; // deux minutes d'historique

        private readonly Func<IMateriel> _fabrique;
        private readonly bool _surveiller;
        private readonly Queue<Action> _ordres = new Queue<Action>();
        private readonly AutoResetEvent _reveil = new AutoResetEvent(false);
        private readonly Dictionary<Famille, List<float>> _historiques = new Dictionary<Famille, List<float>>();
        private readonly Dictionary<Famille, float> _maximums = new Dictionary<Famille, float>();
        private readonly HashSet<string> _dejaTourne = new HashSet<string>();

        private Thread _fil;
        private volatile bool _stop;
        private volatile bool _annulerVerification;
        private IMateriel _mat;
        private Pilotage _pilotage;
        private PilotageGraphique _graphique;
        private List<string> _declarees = new List<string>(); // prises notées dans la trace de session
        private Reglages _reglages;
        private bool _pret;
        private bool _veille;
        private DateTime _finVeille = DateTime.MinValue;
        private bool _verification;
        private float _avancement;
        private string _erreur;
        private string _conflit;
        private DateTime _prochainConflit = DateTime.MinValue;
        private string _reperage;
        private DateTime _finReperage;
        private bool _redemarrer;
        private readonly IEcran _ecran;
        private readonly Func<IMateriel, ICharge> _charge;
        private readonly SuiviPartie _partie = new SuiviPartie();
        private readonly SuiviPoussiere _poussiere;
        private readonly List<Bilan> _parties;
        private EssaiRefroidissement _essai;
        private EtatPoussiere _etatPoussiere = new EtatPoussiere();
        private DateTime _prochainePoussiere = DateTime.MinValue;
        private Mode _effectif;
        private Raison _raison;

        /// <summary>Lu directement par la page Historique.</summary>
        public readonly Historique Historique;
        private readonly List<EssaiGarde> _essais;
        private readonly SuiviProgrammes _programmes = new SuiviProgrammes();
        private readonly DateTime _finRodage = DateTime.UtcNow.AddMinutes(10);
        private bool _consommationNotee;
        private ModeFrais _frais;
        private bool _fraisParJeu;
        private List<JeuVu> _jeux = JeuxVus.Lire();
        private string _cleJeu = "";

        public Moteur(Func<IMateriel> fabrique, Reglages reglages, bool surveiller, IEcran ecran, Func<IMateriel, ICharge> charge)
        {
            _fabrique = fabrique;
            _reglages = reglages.Copie();
            _effectif = (Mode)_reglages.Mode;
            _surveiller = surveiller;
            _ecran = ecran;
            _charge = charge;
            Historique = new Historique(Dossiers.Historique);
            _parties = Parties.Lire();
            _essais = (Fichiers.LireJson<List<EssaiGarde>>(Dossiers.Essais) ?? new List<EssaiGarde>()).Where(x => x != null && x.Degres > 0 && x.Date > DateTime.MinValue).ToList();
            _poussiere = new SuiviPoussiere(Fichiers.LireJson<List<JourMesure>>(Dossiers.Poussiere), j => Fichiers.EcrireJson(Dossiers.Poussiere, j));
        }

        public event Action<Instantane> Publie;
        public event Action<ResultatVerification> VerificationFinie;

        /// <summary>Vrai quand la fenêtre se voit. Sinon, inutile de chercher quel programme travaille.</summary>
        public volatile bool Regarde = true;

        /// <summary>Vrai quand des températures sont à l'écran, dans la fenêtre, la petite fenêtre ou au-dessus du jeu.</summary>
        public volatile bool Montre = true;

        // --- commandes venant de l'interface --------------------------------

        public void Demarrer()
        {
            _fil = new Thread(Boucle) { IsBackground = true, Name = "Alizé - capteurs" };
            _fil.SetApartmentState(ApartmentState.MTA);
            _fil.Start();
        }

        public void Arreter()
        {
            _stop = true;
            _annulerVerification = true;
            _reveil.Set();
            if (_fil != null && !_fil.Join(8000)) Journal.Ecrire("Le fil des capteurs ne s'est pas arrêté à temps");
        }

        public void Appliquer(Reglages r)
        {
            // Pendant qu'on fait glisser une barre, seul le dernier réglage compte.
            if (Interlocked.Exchange(ref _nouveaux, r.Copie()) == null)
                Ordonner(() => _reglages = Interlocked.Exchange(ref _nouveaux, null) ?? _reglages);
        }

        private Reglages _nouveaux;

        public void Verifier()
        {
            _annulerVerification = false;
            Ordonner(LancerVerification);
        }

        public void AnnulerVerification()
        {
            _annulerVerification = true;
        }

        /// <summary>Fait tourner un ventilo à fond quelques secondes pour le reconnaître à l'oreille.</summary>
        public void Reperer(string id)
        {
            Ordonner(() =>
            {
                FinirReperage();
                _mat.Regler(id, 100);
                _reperage = id;
                _finReperage = DateTime.UtcNow.AddSeconds(6);
            });
        }

        // --- test de refroidissement ---------------------------------------

        public void TesterRefroidissement()
        {
            Ordonner(() =>
            {
                if (_essai != null && _essai.Etat.EnCours) return;
                _essai = new EssaiRefroidissement(_charge(_mat), _effectif, _reglages.Portable);
            });
        }

        public void ArreterTest()
        {
            Ordonner(() => { if (_essai != null) _essai.Interrompre(); });
        }

        public void OublierTest()
        {
            Ordonner(() => { if (_essai != null && !_essai.Etat.EnCours) _essai = null; });
        }

        /// <summary>L'utilisateur vient de dépoussiérer : la comparaison repart de zéro.</summary>
        public void NettoyageFait()
        {
            Ordonner(() =>
            {
                _poussiere.Repartir();
                _etatPoussiere = _poussiere.Evaluer();
            });
        }

        public void EntrerEnVeille()
        {
            _annulerVerification = true;
            var fait = new ManualResetEvent(false);
            Ordonner(() =>
            {
                if (_essai != null) _essai.Interrompre();
                RendreVentilos();
                _veille = true;
                _finVeille = DateTime.MaxValue;
                fait.Set();
            });
            fait.WaitOne(1500);
        }

        public void SortirDeVeille()
        {
            Ordonner(() => _finVeille = DateTime.UtcNow.AddSeconds(8));
        }

        private void Ordonner(Action a)
        {
            lock (_ordres) _ordres.Enqueue(a);
            _reveil.Set();
        }

        // --- boucle principale ----------------------------------------------

        private void Boucle()
        {
            try
            {
                _mat = _fabrique();
                _frais = new ModeFrais(_mat.Puissance, Dossiers.Frais);
                _mat.Ouvrir();
                _pilotage = new Pilotage(_mat);
                _graphique = new PilotageGraphique(_mat);
                _redemarrer = _surveiller && Session.PlantageDepuisDemarrage();
                Historique.Charger(DateTime.UtcNow);
                _etatPoussiere = _poussiere.Evaluer();
                _pret = true;
            }
            catch (Exception e)
            {
                Journal.Ecrire("Ouverture des capteurs impossible", e);
                RendreFrais();
                _erreur = "Impossible de lire les capteurs de ce PC.";
                Publier();
                return;
            }

            Stopwatch horloge = Stopwatch.StartNew();
            double avant = 0;
            int erreurs = 0;

            while (!_stop)
            {
                try
                {
                    ExecuterOrdres();
                    if (_stop) break;

                    double maintenant = horloge.Elapsed.TotalSeconds;
                    float dt = Courbes.Borner((float)(maintenant - avant), 0.1f, 5f);
                    avant = maintenant;

                    if (_veille && DateTime.UtcNow >= _finVeille) _veille = false;
                    _mat.Lire();
                    if (_reperage != null && DateTime.UtcNow >= _finReperage) FinirReperage();
                    Suivre(dt);
                    if (!_veille && _reperage == null) Piloter(dt);
                    ChercherConflit();
                    erreurs = 0;
                    _erreur = null;
                }
                catch (Exception e)
                {
                    erreurs++;
                    if (erreurs <= 3) Journal.Ecrire("Lecture des capteurs", e);
                    if (erreurs == 5)
                    {
                        _erreur = "Les capteurs ne répondent plus. Le BIOS a repris les ventilos.";
                        try { RendreVentilos(); }
                        catch (Exception e2) { Journal.Ecrire("Retour au BIOS", e2); }
                    }
                }

                Memoriser();
                Publier();
                // Réveillé par un réglage : au plus sept lectures des capteurs par seconde, même si une barre bouge sans arrêt.
                if (_reveil.WaitOne(Tranquille() ? 2000 : 1000) && !_stop) Thread.Sleep(Math.Max(0, 150 - (int)((horloge.Elapsed.TotalSeconds - avant) * 1000)));
            }

            RendreFrais();
            try
            {
                if (_essai != null) _essai.Interrompre();
                RendreVentilos();
                _mat.Fermer();
            }
            catch (Exception e)
            {
                Journal.Ecrire("Fermeture des capteurs", e);
            }

            Historique.Clore();
            Bilan b = _partie.Terminer(DateTime.UtcNow);
            if (b != null) Parties.Ajouter(_parties, b);
            Session.Effacer();
        }

        private void RendreVentilos()
        {
            _pilotage.RendreTout();
            _graphique.RendreTout();
        }

        private void RendreFrais()
        {
            try { if (_frais != null) _frais.Rendre(); }
            catch (Exception e) { Journal.Ecrire("Fin du mode Frais", e); }
        }

        /// <summary>Historique, jeu en cours, poussière et test : tout ce qui observe sans toucher aux ventilos.</summary>
        private void Suivre(float dt)
        {
            DateTime utc = DateTime.UtcNow;
            CapteurTemp c = Choix.Processeur(_mat.Temperatures), g = Choix.CarteGraphique(_mat.Temperatures);
            CapteurTemp m = Choix.CarteMere(_mat.Temperatures, _reglages.CapteurCarteMere), d = Choix.Stockage(_mat.Temperatures);
            float? cpu = c == null ? null : c.Valeur, gpu = g == null ? null : g.Valeur, carte = m == null ? null : m.Valeur;
            float? ventilos = VitesseMoyenne();

            _partie.Chaud = _reglages.Portable ? 90f : 80f;
            bool lecteur;
            string devant = _ecran.PleinEcran(out lecteur);
            Bilan b = _partie.Tour(utc, devant, lecteur, _mat.Details.ChargeGpu, cpu, gpu, ventilos, dt);
            if (b != null) Parties.Ajouter(_parties, b);
            if (!_partie.EnJeu) _cleJeu = "";
            else if (_cleJeu.Length == 0)
            {
                _cleJeu = string.IsNullOrEmpty(_ecran.Programme) ? _partie.Nom : _ecran.Programme.ToLowerInvariant();
                _jeux = JeuxVus.Noter(_jeux, _cleJeu, _partie.Nom, utc);
            }

            try { _frais.Tour(Automatisme.Frais(_reglages, _partie.EnJeu, _cleJeu, out _fraisParJeu), utc, _mat.Details.MhzCpu, _mat.Details.ChargeCpu); }
            catch (Exception e) { Journal.Ecrire("Mode Frais", e); }

            if (Regarde) _programmes.Tour(utc);
            if (!_consommationNotee && _surveiller && utc >= _finRodage)
            {
                _consommationNotee = true;
                Journal.Ecrire("Alizé utilise " + SuiviProgrammes.Soi());
            }

            Raison raison;
            Mode mode = Automatisme.Choisir(_reglages, _partie.EnJeu, DateTime.Now, out raison, _cleJeu);
            if (mode != Mode.Bios && !EstVerifie())
            {
                // Ventilos pas encore vérifiés sur cette carte mère : le BIOS garde la main, et l'interface doit le dire.
                mode = Mode.Bios;
                raison = Raison.Choisi;
            }

            _effectif = mode;
            _raison = raison;

            Historique.Noter(utc, cpu, gpu, carte, d == null ? null : d.Valeur, ventilos);
            if (_essai != null)
            {
                bool avant = _essai.Etat.EnCours;
                _essai.Tour(dt, cpu);
                if (avant && !_essai.Etat.EnCours && _essai.Etat.Verdict != Verdict.Interrompu) GarderEssai(_essai.Etat, DateTime.Now);
            }
            else if (!_frais.Actif) _poussiere.Noter(utc, cpu, carte, _mat.Details.ChargeCpu, mode);
            if (utc >= _prochainePoussiere)
            {
                _prochainePoussiere = utc.AddMinutes(10);
                _etatPoussiere = _poussiere.Evaluer();
            }
        }

        /// <summary>Retient ce test et le compare au précédent, sur le même type de PC.</summary>
        private void GarderEssai(EtatEssai e, DateTime quand)
        {
            e.Avant = _essais.LastOrDefault(x => x.Portable == e.Portable);
            e.Frais = _frais.Actif;
            _essais.Add(new EssaiGarde { Quand = quand.ToString("s", CultureInfo.InvariantCulture), Mode = (int)e.Mode, Portable = e.Portable, Frais = e.Frais, Degres = EssaiRefroidissement.Resume(e) });
            while (_essais.Count > 30) _essais.RemoveAt(0);
            Fichiers.EcrireJson(Dossiers.Essais, _essais);
        }

        private float? VitesseMoyenne()
        {
            var v = new List<float>();
            foreach (ReglageVentilo r in _reglages.Ventilos)
            {
                CapteurTours t = _mat.Tours.FirstOrDefault(x => x.Id == r.IdTours);
                if (t != null && t.Tours.HasValue && r.ToursMax > 0) v.Add(Courbes.Borner(100 * t.Tours.Value / r.ToursMax, 0, 100));
            }

            return v.Count == 0 ? (float?)null : v.Average();
        }

        /// <summary>
        /// Rien à l'écran, aucun ventilo tenu, ni jeu, ni test : une mesure toutes les deux secondes suffit.
        /// Dès qu'Alizé tient un ventilo, c'est toujours chaque seconde.
        /// </summary>
        private bool Tranquille()
        {
            return !Montre && _pret && !_pilotage.Actif && !_graphique.Actif && !_partie.EnJeu && !_veille && _reperage == null && (_essai == null || !_essai.Etat.EnCours);
        }

        private void ExecuterOrdres()
        {
            while (true)
            {
                Action a;
                lock (_ordres)
                {
                    if (_ordres.Count == 0) return;
                    a = _ordres.Dequeue();
                }

                a();
            }
        }

        private void Piloter(float dt)
        {
            // Une vérification faite sur une autre carte mère ne vaut plus rien.
            bool boitier = _effectif != Mode.Bios && EstVerifie();
            int graphique = _reglages.Portable || !_reglages.GraphiqueEnMarche ? 0 : _reglages.VitesseGraphique;

            // On note ce qu'on va prendre avant de le prendre : si l'appli tombe, le gardien sait quoi remettre.
            var voulues = new List<string>();
            if (boitier) voulues.AddRange(_reglages.Ventilos.Where(v => v.Repond && v.Gere).Select(v => v.Id));
            if (graphique > 0) voulues.AddRange(_mat.SortiesGraphiques.Select(s => s.Id));
            Declarer(voulues.Union(_pilotage.SortiesTenues).Union(_graphique.SortiesTenues).ToList());

            if (boitier || _effectif == Mode.Bios) _pilotage.Tour(_reglages, _effectif, dt);
            else _pilotage.RendreTout();
            _graphique.Tour(graphique, dt);

            bool actif = _pilotage.Actif || _graphique.Actif;
            if (_surveiller && actif) Gardien.Assurer();
            if (!actif && voulues.Count == 0) Declarer(voulues);
        }

        private void Declarer(List<string> prises)
        {
            if (!_surveiller || prises.SequenceEqual(_declarees)) return;
            _declarees = prises;
            if (prises.Count == 0) Session.Effacer();
            else Session.Commencer(prises);
        }

        private bool EstVerifie()
        {
            return !_reglages.Portable && _reglages.CarteVerifiee.Length > 0 && _reglages.CarteVerifiee == Signature() && _reglages.Ventilos.Any(v => v.Repond);
        }

        private string Signature()
        {
            return _mat.Infos.Fabricant + "|" + _mat.Infos.Carte + "|" + _mat.Infos.Puces;
        }

        private void FinirReperage()
        {
            if (_reperage == null) return;
            string id = _reperage;
            _reperage = null;
            float? voulu = _pilotage.Applique(id);
            if (voulu.HasValue) _mat.Regler(id, voulu.Value);
            else _mat.RendreAuBios(id);
        }

        // --- vérification des ventilos --------------------------------------

        private void LancerVerification()
        {
            if (_reglages.Portable) return; // jamais sur un portable, même si l'interface se trompe
            FinirReperage();
            if (_essai != null) _essai.Interrompre();
            RendreVentilos();
            _verification = true;
            _avancement = 0;
            Publier();

            if (_surveiller)
            {
                Session.Commencer(_mat.Sorties.Select(s => s.Id));
                Gardien.Assurer();
            }

            ResultatVerification resultat;
            try
            {
                var v = new Verification(_mat, Attendre, a => _avancement = a);
                resultat = v.Lancer();
            }
            catch (Exception e)
            {
                Journal.Ecrire("Vérification des ventilos", e);
                resultat = new ResultatVerification { Arret = Langue.T("La vérification a échoué. Les ventilos sont revenus au réglage du BIOS.") };
            }

            if (_surveiller) Session.Effacer();
            _declarees = new List<string>();
            _verification = false;

            if (resultat.Terminee)
            {
                // On garde les noms et les choix déjà faits par l'utilisateur.
                foreach (ReglageVentilo v in resultat.Ventilos)
                {
                    ReglageVentilo ancien = _reglages.Ventilos.FirstOrDefault(a => a.IdTours == v.IdTours);
                    CapteurTours capteur = _mat.Tours.FirstOrDefault(t => t.Id == v.IdTours);
                    string brut = capteur == null ? "" : capteur.Nom;
                    v.Nom = ancien != null && !string.IsNullOrEmpty(ancien.Nom) ? ancien.Nom : Francais.NomVentilo(brut);
                    v.Source = ancien != null
                        ? ancien.Source
                        : (int)(brut.StartsWith("CPU", StringComparison.OrdinalIgnoreCase) ? Source.Processeur : Source.PlusChaud);
                    // Une prise de pompe (watercooling) reste au BIOS tant que l'utilisateur n'en décide pas autrement.
                    if (ancien != null)
                    {
                        v.CourbeAPart = ancien.CourbeAPart;
                        v.Fixe = ancien.Fixe;
                        v.Courbe = ancien.Courbe;
                    }

                    v.Gere = ancien != null ? ancien.Gere : brut.IndexOf("pump", StringComparison.OrdinalIgnoreCase) < 0;
                }

                _reglages.Ventilos = resultat.Ventilos.OrderBy(v => v.IdTours, StringComparer.Ordinal).ToList();
                _reglages.CarteVerifiee = Signature();
                resultat.Carte = Signature();
                resultat.Ventilos = _reglages.Ventilos.Select(v => v.Copie()).ToList();
            }

            Action<ResultatVerification> suite = VerificationFinie;
            if (suite != null) suite(resultat);
        }

        private bool Attendre(double secondes)
        {
            DateTime fin = DateTime.UtcNow.AddSeconds(secondes);
            while (DateTime.UtcNow < fin)
            {
                if (_annulerVerification || _stop) return false;
                Thread.Sleep(50);
            }

            Memoriser();
            Publier();
            return true;
        }

        // --- mise en forme pour l'interface ----------------------------------

        private void Memoriser()
        {
            if (!_pret) return;
            Noter(Famille.Processeur, Choix.Processeur(_mat.Temperatures));
            Noter(Famille.CarteGraphique, Choix.CarteGraphique(_mat.Temperatures));
            Noter(Famille.CarteMere, Choix.CarteMere(_mat.Temperatures, _reglages.CapteurCarteMere));
            Noter(Famille.Stockage, Choix.Stockage(_mat.Temperatures));
        }

        private void Noter(Famille f, CapteurTemp c)
        {
            if (c == null || !c.Valeur.HasValue) return;
            List<float> h;
            if (!_historiques.TryGetValue(f, out h)) _historiques[f] = h = new List<float>();
            h.Add(c.Valeur.Value);
            if (h.Count > Memoire) h.RemoveAt(0);
            float max;
            if (!_maximums.TryGetValue(f, out max) || c.Valeur.Value > max) _maximums[f] = c.Valeur.Value;
        }

        private Mesure Mesurer(Famille f, CapteurTemp c, string nomParDefaut)
        {
            var m = new Mesure { Famille = f, Nom = nomParDefaut };
            if (c != null)
            {
                m.Valeur = c.Valeur;
                if (f == Famille.Stockage && !string.IsNullOrEmpty(c.Materiel)) m.Nom = c.Materiel;
            }

            float max;
            if (_maximums.TryGetValue(f, out max)) m.Max = max;
            List<float> h;
            if (_historiques.TryGetValue(f, out h)) m.Historique = h.ToArray();
            return m;
        }

        private void Publier()
        {
            Action<Instantane> suite = Publie;
            if (suite == null) return;

            var i = new Instantane { Pret = _pret, Erreur = Langue.T(_erreur), Mode = (Mode)_reglages.Mode, ModeEffectif = (Mode)_reglages.Mode, Portable = _reglages.Portable };
            if (_pret)
            {
                InfosPc pc = _mat.Infos;
                CapteurTemp carte = Choix.CarteMere(_mat.Temperatures, _reglages.CapteurCarteMere);
                i.Infos = pc;
                i.Mesures = new[]
                {
                    Mesurer(Famille.Processeur, Choix.Processeur(_mat.Temperatures), pc.Processeur),
                    Mesurer(Famille.CarteGraphique, Choix.CarteGraphique(_mat.Temperatures), pc.CarteGraphique),
                    Mesurer(Famille.CarteMere, carte, pc.Carte),
                    Mesurer(Famille.Stockage, Choix.Stockage(_mat.Temperatures), "")
                };
                i.CapteursCarteMere = _mat.Temperatures
                    .Where(t => t.Famille == Famille.CarteMere && t.Valeur.HasValue && t.Valeur > 5 && t.Valeur < 115).ToList();
                i.CapteurCarteMere = carte == null ? "" : carte.Id;
                i.Avertissement = _pilotage.Avertissement ?? (_redemarrer
                    ? Langue.T("Alizé s'est arrêté brutalement tout à l'heure. Redémarre le PC pour que le BIOS reprenne les ventilos.")
                    : null);
                i.Conflit = _conflit;
                i.Carte = Signature();
                i.Verifie = EstVerifie();
                i.NombreReglables = _reglages.Ventilos.Count(v => v.Repond);
                i.GraphiqueReglable = !_reglages.Portable && _mat.SortiesGraphiques.Count > 0;
                i.GraphiqueRefuse = _graphique.Refuse;
                i.Ventilos = VoirVentilos(i.Verifie);
                i.VerificationEnCours = _verification;
                i.Avancement = _avancement;
                i.VentMoyen = Moyenne(i.Ventilos);
                i.ModeEffectif = _effectif;
                i.Raison = _raison;
                i.EnJeu = _partie.EnJeu;
                i.NomJeu = _partie.Nom;
                i.CleJeu = _partie.EnJeu ? _cleJeu ?? "" : "";
                i.Details = _mat.Details;
                i.Disques = _mat.Disques.ToList();
                i.Batterie = _reglages.Portable ? _mat.Batterie : null; // sur une tour, ce serait un onduleur
                i.Gourmands = _programmes.Liste;
                i.FraisVoulu = _reglages.Frais;
                i.FraisActif = _frais.Actif;
                i.FraisParJeu = _fraisParJeu;
                i.FraisRefuse = _frais.Refuse;
                i.FraisSansEffet = _frais.SansEffet;
                i.Jeux = _jeux;
                i.DernierePartie = _parties.LastOrDefault();
                i.Poussiere = _etatPoussiere;
                if (_essai != null) i.Essai = Copier(_essai.Etat);
            }

            try { suite(i); }
            catch (Exception e) { Journal.Ecrire("Affichage", e); }
        }

        private static EtatEssai Copier(EtatEssai e)
        {
            return new EtatEssai
            {
                EnCours = e.EnCours, Avancement = e.Avancement, Temperature = e.Temperature, Verdict = e.Verdict,
                Depart = e.Depart, Max = e.Max, Secondes = e.Secondes, Mode = e.Mode, Portable = e.Portable, Stable = e.Stable, Avant = e.Avant, Frais = e.Frais
            };
        }

        private List<VueVentilo> VoirVentilos(bool verifie)
        {
            var vues = new List<VueVentilo>();
            foreach (CapteurTours t in _mat.Tours.Where(t => !t.Graphique))
            {
                if (t.Tours.HasValue && t.Tours.Value >= 60) _dejaTourne.Add(t.Id);
                ReglageVentilo r = verifie ? _reglages.Ventilos.FirstOrDefault(v => v.IdTours == t.Id) : null;
                if (r == null && !_dejaTourne.Contains(t.Id)) continue; // prise vide

                float? applique = r == null ? null : _pilotage.Applique(r.Id);
                float? pourcent = applique;
                if (!pourcent.HasValue && r != null && r.ToursMax > 0 && t.Tours.HasValue)
                    pourcent = Courbes.Borner(100f * t.Tours.Value / r.ToursMax, 0, 100);

                EtatVentilo etat = EtatVentilo.Bios;
                if (r != null && _pilotage.EstArrete(r.Id)) etat = EtatVentilo.Arrete;
                else if (applique.HasValue) etat = EtatVentilo.Regle;
                else if (r != null && !r.Repond) etat = EtatVentilo.NeRepondPas;

                vues.Add(new VueVentilo
                {
                    Id = r == null ? t.Id : r.Id,
                    Nom = r != null && r.Nom.Length > 0 ? r.Nom : Francais.NomVentilo(t.Nom),
                    Tours = t.Tours,
                    Pourcent = pourcent,
                    Etat = etat
                });
            }

            List<CapteurTours> graphiques = _mat.Tours.Where(t => t.Graphique && t.Tours.HasValue).ToList();
            if (graphiques.Count > 0)
                vues.Add(new VueVentilo
                {
                    Id = "graphique",
                    Nom = Langue.T("Carte graphique"),
                    Tours = graphiques.Max(t => t.Tours.Value),
                    Pourcent = _graphique.Applique,
                    Etat = _graphique.Actif ? EtatVentilo.Regle : EtatVentilo.Carte,
                    Graphique = true
                });
            return vues;
        }

        private static float Moyenne(List<VueVentilo> vues)
        {
            List<VueVentilo> v = vues.Where(x => !x.Graphique).ToList();
            if (v.Count == 0) return 0.35f;
            return Courbes.Borner(v.Average(x => x.Pourcent.HasValue ? x.Pourcent.Value / 100f : Math.Min(1f, (x.Tours ?? 0) / 2000f)), 0, 1);
        }

        private void ChercherConflit()
        {
            if (!_surveiller || DateTime.UtcNow < _prochainConflit) return;
            _prochainConflit = DateTime.UtcNow.AddSeconds(30);
            _conflit = Conflits.Chercher();
        }

        // --- diagnostic à copier ----------------------------------------------

        public void DemanderDiagnostic(Action<string> suite)
        {
            if (!_pret) suite(DiagnosticMinimal());
            else Ordonner(() => suite(Diagnostic()));
        }

        private static string DiagnosticMinimal()
        {
            var s = new StringBuilder();
            s.AppendLine("Diagnostic Alizé " + Programme.Version);
            s.AppendLine("Windows : " + Systeme.VersionWindows());
            s.AppendLine("Pilote PawnIO : " + (Installation.VersionPilote() ?? "absent"));
            s.AppendLine("Les capteurs ne s'ouvrent pas.");
            FinDuJournal(s, 25);
            return s.ToString();
        }

        /// <summary>Les dernières lignes du journal, sans le nom de la session Windows : ce texte part dans un message.</summary>
        internal static void FinDuJournal(StringBuilder s, int combien)
        {
            s.AppendLine();
            s.AppendLine("Fin du journal");
            try
            {
                string[] lignes = File.ReadAllLines(Dossiers.Journal);
                string moi = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                foreach (string l in lignes.Skip(Math.Max(0, lignes.Length - combien))) s.AppendLine("  " + (moi.Length > 3 ? l.Replace(moi, "~") : l));
            }
            catch (Exception)
            {
                s.AppendLine("  vide");
            }
        }

        private string Diagnostic()
        {
            var s = new StringBuilder();
            s.AppendLine("Diagnostic Alizé " + Programme.Version);
            s.AppendLine("Windows : " + Systeme.VersionWindows());
            s.AppendLine("Pilote PawnIO : " + (Installation.VersionPilote() ?? "absent"));
            s.AppendLine("Verre : " + (Theme.Verre ? Vitre.Etat + (Vitre.Floutee ? ", flouté" : ", net") : "thème Classique") + ". Police : " + Police.Etat);
            s.AppendLine("Type de PC : " + (_reglages.Portable ? "portable" : "tour"));
            s.AppendLine("Alizé : " + SuiviProgrammes.Soi());
            s.AppendLine("Mode Frais : " + (_frais.Actif ? _frais.SansEffet ? "actif, sans effet" : "actif" : _frais.Refuse ? "refusé" : "coupé")
                + ". Processeur : " + (_mat.Details.MhzCpu.HasValue ? Math.Round(_mat.Details.MhzCpu.Value) + " MHz" : "vitesse illisible") + ", base " + (_mat.Puissance.Base.HasValue ? Math.Round(_mat.Puissance.Base.Value) + " MHz" : "inconnue"));
            s.AppendLine("Nouvelles versions : " + (MiseAJour.Possible ? MiseAJour.Depot : "pas d'adresse"));
            s.AppendLine("Carte mère : " + _mat.Infos.Fabricant + " / " + _mat.Infos.Carte);
            s.AppendLine("Puce de la carte mère : " + (_mat.Infos.Puces.Length > 0 ? _mat.Infos.Puces : "aucune trouvée"));
            s.AppendLine("Processeur : " + _mat.Infos.Processeur);
            s.AppendLine("Carte graphique : " + _mat.Infos.CarteGraphique);
            s.AppendLine("Autre logiciel de ventilos : " + (Conflits.Chercher() ?? "aucun"));
            s.AppendLine("Mode : " + Francais.NomMode((Mode)_reglages.Mode) + (_raison == Raison.Choisi ? "" : ", remplacé par " + Francais.NomMode(_effectif)));
            if (_reglages.Fixe > 0 || _reglages.Ventilos.Any(v => v.CourbeAPart && v.Fixe > 0))
                s.AppendLine("Vitesse fixe en Perso : " + (_reglages.Fixe > 0 ? _reglages.Fixe + " %" : "non") + string.Concat(_reglages.Ventilos.Where(v => v.CourbeAPart && v.Fixe > 0).Select(v => ", " + v.Nom + " " + v.Fixe + " %").ToArray()));
            s.AppendLine("Charge du processeur : " + Nombre(_mat.Details.ChargeCpu) + " %, " + Nombre(_mat.Details.WattsCpu) + " W");
            s.AppendLine("Charge de la carte graphique : " + Nombre(_mat.Details.ChargeGpu) + " %, " + Nombre(_mat.Details.WattsGpu) + " W, mémoire " + Nombre(_mat.Details.MemoireGpu) + " sur " + Nombre(_mat.Details.MemoireGpuTotale) + " Go");
            s.AppendLine();
            s.AppendLine("Températures");
            foreach (CapteurTemp t in _mat.Temperatures)
                s.AppendLine("  " + Francais.NomFamille(t.Famille) + ", " + t.Nom + " : " + Nombre(t.Valeur) + " °C");
            foreach (Disque d in _mat.Disques)
                if (d.Vie.HasValue) s.AppendLine("  Vie restante, " + d.Nom + " : " + Nombre(d.Vie) + " %");
            s.AppendLine();
            s.AppendLine("Ventilos");
            foreach (CapteurTours t in _mat.Tours)
                s.AppendLine("  " + t.Nom + " : " + Nombre(t.Tours) + " tr/min");
            s.AppendLine();
            s.AppendLine("Ventilos de la carte graphique : " + (_mat.SortiesGraphiques.Count == 0 ? "pas réglables" : _mat.SortiesGraphiques.Count + " réglable(s), "
                + (!_reglages.GraphiqueEnMarche ? "la carte décide" : "toujours en marche à " + _reglages.VitesseGraphique + " %, "
                    + (_graphique.Refuse ? "ils n'obéissent pas" : _graphique.Actif ? "ordre donné : " + Nombre(_graphique.Applique) + " %" : "pas encore pris"))
                + string.Concat(_mat.SortiesGraphiques.Select(x => ", lu : " + Nombre(x.Pourcent) + " %").ToArray())));
            s.AppendLine("Prises réglables annoncées : " + _mat.Sorties.Count);
            if (EstVerifie())
                foreach (ReglageVentilo v in _reglages.Ventilos)
                    s.AppendLine("  " + v.Nom + " : " + (v.Repond ? "répond (" + v.Id + ")" : "ne répond pas") + ", max " + Nombre(v.ToursMax) + " tr/min");
            else
                s.AppendLine("  Vérification pas encore faite");
            FinDuJournal(s, 20);
            return s.ToString();
        }

        private static string Nombre(float? v)
        {
            return v.HasValue ? Math.Round(v.Value).ToString("0", CultureInfo.InvariantCulture) : "?";
        }
    }

    // ------------------------------------------------------------------
    // Session : trace écrite quand Alizé tient les ventilos
    // ------------------------------------------------------------------

    /// <summary>
    /// Tant que ce fichier existe, Alizé tient des ventilos. S'il est encore là alors que l'appli
    /// n'est plus là, c'est qu'elle a planté, et le gardien doit agir.
    /// </summary>
    internal static class Session
    {
        public static void Commencer(IEnumerable<string> sorties)
        {
            try
            {
                Directory.CreateDirectory(Dossiers.Donnees);
                var lignes = new List<string> { Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) };
                lignes.AddRange(sorties);
                File.WriteAllLines(Dossiers.Session, lignes.ToArray());
            }
            catch (Exception e)
            {
                Journal.Ecrire("Trace de session non écrite", e);
            }
        }

        public static void Effacer()
        {
            try
            {
                if (File.Exists(Dossiers.Session)) File.Delete(Dossiers.Session);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Trace de session non effacée", e);
            }
        }

        private static string Marque { get { return Path.Combine(Dossiers.Donnees, "plantage.txt"); } }

        /// <summary>Retient que les ventilos sont restés à fond depuis ce démarrage du PC.</summary>
        public static void NoterPlantage()
        {
            try { File.WriteAllText(Marque, Systeme.HeureDemarrage().Ticks.ToString(CultureInfo.InvariantCulture)); }
            catch (Exception e) { Journal.Ecrire("Plantage non noté", e); }
        }

        public static bool PlantageDepuisDemarrage()
        {
            try
            {
                long t;
                if (!File.Exists(Marque) || !long.TryParse(File.ReadAllText(Marque), out t)) return false;
                if (Math.Abs((new DateTime(t, DateTimeKind.Utc) - Systeme.HeureDemarrage()).TotalMinutes) < 3) return true;
                File.Delete(Marque);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Marque de plantage illisible", e);
            }

            return false;
        }

        /// <summary>Renvoie les prises tenues par le processus donné, ou null s'il s'est fermé proprement.</summary>
        public static List<string> Lire(int processus)
        {
            try
            {
                if (!File.Exists(Dossiers.Session)) return null;
                string[] lignes = File.ReadAllLines(Dossiers.Session);
                int pid;
                if (lignes.Length == 0 || !int.TryParse(lignes[0], out pid) || pid != processus) return null;
                return lignes.Skip(1).Where(l => l.Length > 0).ToList();
            }
            catch (Exception e)
            {
                Journal.Ecrire("Trace de session illisible", e);
                return null;
            }
        }
    }

    /// <summary>
    /// Petit processus qui attend la fin de l'appli. Si elle s'arrête brutalement pendant qu'elle tient
    /// les ventilos, il les met à fond : bruyant, mais sans danger. Un redémarrage remet tout à la normale.
    /// </summary>
    internal static class Gardien
    {
        private static Process _processus;

        public static void Assurer()
        {
            try
            {
                if (_processus != null && !_processus.HasExited) return;
                _processus = Process.Start(new ProcessStartInfo
                {
                    FileName = Systeme.CheminExe,
                    Arguments = "--gardien " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture),
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            catch (Exception e)
            {
                Journal.Ecrire("Gardien non lancé", e);
            }
        }

        public static void Monter(int processus, Func<IMateriel> fabrique, Func<IMateriel> fabriqueGraphique, Action<string> prevenir)
        {
            try
            {
                using (Process p = Process.GetProcessById(processus)) p.WaitForExit();
            }
            catch (ArgumentException)
            {
                // Déjà terminé : on vérifie quand même la trace.
            }

            List<string> toutes = Session.Lire(processus);
            if (toutes == null || toutes.Count == 0) return;
            List<string> tenues = toutes.Where(id => !SortieVentilo.EstGraphique(id)).ToList(), graphiques = toutes.Where(SortieVentilo.EstGraphique).ToList();

            if (tenues.Count > 0) MettreAFond(tenues, fabrique);
            try
            {
                if (graphiques.Count > 0) RendreCarte(graphiques, fabriqueGraphique);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Retour à la carte graphique", e);
            }

            Session.Effacer();
            if (tenues.Count > 0)
                prevenir(Langue.T("Alizé s'est arrêté brutalement. Par sécurité, les ventilos tournent à fond.\n\nRedémarre le PC pour revenir à la normale."));
        }

        /// <summary>La carte graphique sait se refroidir seule : on lui rend la main au lieu de la mettre à fond.</summary>
        private static void RendreCarte(List<string> graphiques, Func<IMateriel> fabrique)
        {
            Journal.Ecrire("Alizé s'est arrêté brutalement, la carte graphique reprend ses ventilos");
            IMateriel carte = fabrique();
            carte.Ouvrir();
            foreach (string id in graphiques) carte.RendreAuBios(id);
            carte.Fermer();
        }

        private static void MettreAFond(List<string> tenues, Func<IMateriel> fabrique)
        {
            Journal.Ecrire("Alizé s'est arrêté brutalement, les ventilos passent à fond");
            IMateriel mat = fabrique();
            mat.Ouvrir();
            for (int essai = 0; essai < 3; essai++)
            {
                foreach (string id in tenues) mat.Regler(id, 100);
                Thread.Sleep(400);
                mat.Lire();
            }

            // Volontairement pas de mat.Fermer() : il rendrait les anciennes vitesses.
            Session.NoterPlantage();
        }
    }
}
