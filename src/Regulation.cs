using System;
using System.Collections.Generic;
using System.Linq;

namespace Alize
{
    /// <summary>Le matériel vu par Alizé. Une version réelle, une version simulée pour les tests.</summary>
    internal interface IMateriel
    {
        void Ouvrir();
        void Lire();
        void Fermer();
        InfosPc Infos { get; }
        IList<CapteurTemp> Temperatures { get; }
        IList<CapteurTours> Tours { get; }
        IList<SortieVentilo> Sorties { get; }
        IList<SortieVentilo> SortiesGraphiques { get; } // à part : elles ne passent pas par la vérification
        DetailsPc Details { get; }
        IList<Disque> Disques { get; }
        EtatBatterie Batterie { get; }
        IPuissance Puissance { get; }
        void Regler(string idSortie, float pourcent);
        void RendreAuBios(string idSortie);
    }

    // ------------------------------------------------------------------
    // Courbes : quelle vitesse pour quelle température
    // ------------------------------------------------------------------

    internal static class Courbes
    {
        /// <summary>Aucun mode ne descend en dessous. En dessous, beaucoup de ventilos calent.</summary>
        public const float Plancher = 30f;

        /// <summary>À partir de là, tous les ventilos passent à fond, quel que soit le mode.</summary>
        public const float Urgence = 90f;

        private static readonly PointCourbe[] Silencieux =
        {
            new PointCourbe(45, 30), new PointCourbe(60, 40), new PointCourbe(75, 65), new PointCourbe(85, 100)
        };

        private static readonly PointCourbe[] Equilibre =
        {
            new PointCourbe(40, 40), new PointCourbe(60, 55), new PointCourbe(75, 80), new PointCourbe(82, 100)
        };

        private static readonly PointCourbe[] Performance =
        {
            new PointCourbe(40, 60), new PointCourbe(60, 80), new PointCourbe(72, 100)
        };

        public static readonly PointCourbe[] PersoDepart =
        {
            new PointCourbe(35, 35), new PointCourbe(50, 45), new PointCourbe(65, 60),
            new PointCourbe(75, 80), new PointCourbe(85, 100)
        };

        /// <summary>Jusque-là, une vitesse fixe ne bouge pas. Au-dessus, elle monte jusqu'à 100 % avant l'urgence : le PC passe avant le silence.</summary>
        public const float FinFixe = 80f;

        /// <summary>Vitesse fixe, écrite comme une courbe plate : tout le reste (sécurités, lissage, dessin) marche sans rien savoir de plus.</summary>
        public static List<PointCourbe> Fixe(int pourcent)
        {
            float p = Borner(pourcent, Plancher, 100);
            return new List<PointCourbe> { new PointCourbe(35, p), new PointCourbe(50, p), new PointCourbe(65, p), new PointCourbe(FinFixe, p), new PointCourbe(88, 100) };
        }

        /// <summary>Carte graphique : la vitesse choisie au repos, puis de plus en plus vite dès qu'elle travaille.</summary>
        public static List<PointCourbe> Graphique(int pourcent)
        {
            float p = Borner(pourcent, Plancher, 100);
            return new List<PointCourbe> { new PointCourbe(35, p), new PointCourbe(58, p), new PointCourbe(70, Math.Max(p, 60)), new PointCourbe(78, Math.Max(p, 85)), new PointCourbe(83, 100) };
        }

        public static IList<PointCourbe> Pour(Mode mode, Reglages r)
        {
            switch (mode)
            {
                case Mode.Silencieux: return Silencieux;
                case Mode.Performance: return Performance;
                case Mode.Perso: return r.Fixe > 0 ? Fixe(r.Fixe) : r.CourbePerso;
                default: return Equilibre;
            }
        }

        /// <summary>Courbe d'un ventilo précis : en mode Perso, il peut avoir la sienne, ou sa propre vitesse fixe.</summary>
        public static IList<PointCourbe> PourVentilo(Mode mode, Reglages r, ReglageVentilo v)
        {
            if (mode != Mode.Perso || !v.CourbeAPart || v.Courbe == null) return Pour(mode, r);
            return v.Fixe > 0 ? Fixe(v.Fixe) : v.Courbe;
        }

        /// <summary>En dessous, on ne descend pas. Une vitesse fixe est un choix précis : la vitesse minimale ne la remonte pas.</summary>
        public static float Mini(Mode mode, Reglages r, ReglageVentilo v)
        {
            bool fixe = mode == Mode.Perso && (v.CourbeAPart && v.Courbe != null ? v.Fixe : r.Fixe) > 0;
            return fixe ? Plancher : r.VitesseMini;
        }

        public static float Interpoler(IList<PointCourbe> c, float t)
        {
            if (c == null || c.Count == 0) return 100f;
            if (t <= c[0].T) return c[0].P;
            for (int i = 1; i < c.Count; i++)
            {
                if (t > c[i].T) continue;
                float largeur = c[i].T - c[i - 1].T;
                if (largeur <= 0) return Math.Max(c[i].P, c[i - 1].P);
                return c[i - 1].P + (c[i].P - c[i - 1].P) * (t - c[i - 1].T) / largeur;
            }

            return c[c.Count - 1].P;
        }

        /// <summary>
        /// Rend une courbe toujours sûre : 5 points, jamais sous le plancher, jamais plus lente quand ça chauffe,
        /// et à fond au dernier point, qui reste sous le seuil d'urgence.
        /// </summary>
        public static List<PointCourbe> Assainir(IEnumerable<PointCourbe> points)
        {
            List<PointCourbe> c = (points ?? new PointCourbe[0])
                .Where(p => p != null && !float.IsNaN(p.T) && !float.IsNaN(p.P) && !float.IsInfinity(p.T) && !float.IsInfinity(p.P))
                .Select(p => new PointCourbe(Borner(p.T, 25, 88), Borner(p.P, Plancher, 100)))
                .OrderBy(p => p.T).ToList();

            if (c.Count != 5) c = PersoDepart.Select(p => new PointCourbe(p.T, p.P)).ToList();

            for (int i = 1; i < c.Count; i++)
                if (c[i].P < c[i - 1].P) c[i].P = c[i - 1].P;

            c[c.Count - 1].P = 100;
            return c;
        }

        public static float Borner(float v, float min, float max)
        {
            return v < min ? min : v > max ? max : v;
        }
    }

    /// <summary>Lisse la commande d'un ventilo : il monte vite, il redescend doucement, il ne fait pas le yoyo.</summary>
    internal sealed class Regulateur
    {
        private float? _temperature;
        private float? _commande;

        public float Suivant(float brute, IList<PointCourbe> courbe, float mini, float dt)
        {
            if (!_temperature.HasValue) _temperature = brute;
            float inertie = brute > _temperature.Value ? 3f : 15f;
            _temperature += (brute - _temperature.Value) * (1f - (float)Math.Exp(-dt / inertie));

            if (brute >= Courbes.Urgence)
            {
                _commande = 100f;
                return 100f;
            }

            float plancher = Math.Max(Courbes.Plancher, mini);
            float vise = Courbes.Borner(Math.Max(plancher, Courbes.Interpoler(courbe, _temperature.Value)), plancher, 100f);

            if (!_commande.HasValue) _commande = vise;
            else _commande += Courbes.Borner(vise - _commande.Value, -4f * dt, 12f * dt);

            return Courbes.Borner(_commande.Value, plancher, 100f);
        }
    }

    // ------------------------------------------------------------------
    // Choix du bon capteur parmi tous ceux du PC
    // ------------------------------------------------------------------

    internal static class Choix
    {
        private static bool Plausible(float? v)
        {
            return v.HasValue && v.Value > 5 && v.Value < 115;
        }

        public static CapteurTemp Processeur(IEnumerable<CapteurTemp> tous)
        {
            List<CapteurTemp> c = tous.Where(t => t.Famille == Famille.Processeur && Plausible(t.Valeur)).ToList();
            string[] preferes = { "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)", "Core (Tdie)", "CCDs Max (Tdie)", "Core Max", "CPU Cores" };
            foreach (string nom in preferes)
            {
                CapteurTemp trouve = c.FirstOrDefault(t => string.Equals(t.Nom, nom, StringComparison.OrdinalIgnoreCase));
                if (trouve != null) return trouve;
            }

            return c.OrderByDescending(t => t.Valeur.Value).FirstOrDefault();
        }

        public static CapteurTemp CarteGraphique(IEnumerable<CapteurTemp> tous)
        {
            List<CapteurTemp> c = tous.Where(t => t.Famille == Famille.CarteGraphique && Plausible(t.Valeur)).OrderBy(t => t.Rang).ToList();
            return c.FirstOrDefault(t => t.Nom == "GPU Core") ?? c.FirstOrDefault();
        }

        public static CapteurTemp CarteMere(IEnumerable<CapteurTemp> tous, string idChoisi)
        {
            List<CapteurTemp> c = tous.Where(t => t.Famille == Famille.CarteMere).ToList();
            CapteurTemp choisi = c.FirstOrDefault(t => t.Id == idChoisi);
            if (choisi != null) return choisi;
            return c.Where(t => Plausible(t.Valeur) && Note(t.Nom) > 0).OrderByDescending(t => Note(t.Nom)).FirstOrDefault();
        }

        private static int Note(string nom)
        {
            string n = (nom ?? "").ToLowerInvariant();
            if (n.Contains("cpu") || n.Contains("tctl") || n.Contains("external") || n.Contains("auxtin")) return 0;
            if (n.Contains("system") || n.Contains("systin") || n.Contains("motherboard") || n.Contains("mainboard")) return 4;
            if (n.Contains("chipset") || n.Contains("pch")) return 3;
            if (n.Contains("vrm") || n.Contains("mos")) return 2;
            return 1;
        }

        public static CapteurTemp Stockage(IEnumerable<CapteurTemp> tous)
        {
            // Le disque le plus chaud, sans confondre avec ses seuils d'alerte.
            return tous.Where(t => t.Famille == Famille.Stockage && Plausible(t.Valeur) && EstVraieTemperature(t.Nom))
                .OrderByDescending(t => t.Valeur.Value).FirstOrDefault();
        }

        public static bool EstVraieTemperature(string nom)
        {
            string n = (nom ?? "").ToLowerInvariant();
            return !n.Contains("distance") && !n.Contains("warning") && !n.Contains("critical") && !n.Contains("limit");
        }
    }

    // ------------------------------------------------------------------
    // Vérification : quel réglage commande vraiment quel ventilo ?
    // ------------------------------------------------------------------

    internal sealed class ResultatVerification
    {
        public bool Terminee;
        public string Arret;
        public string Carte = ""; // la carte mère sur laquelle la vérification a été faite
        public List<ReglageVentilo> Ventilos = new List<ReglageVentilo>();
    }

    /// <summary>
    /// Met tout à fond, puis ralentit une prise à la fois à 45 % et regarde quel ventilo ralentit.
    /// Aucun ventilo n'est arrêté, et tout revient au BIOS à la fin, même en cas d'erreur.
    /// </summary>
    internal sealed class Verification
    {
        public const float VitesseEssai = 45f;
        private const float BaisseMini = 0.12f;
        private const float BaisseNette = 0.28f;
        private const float TemperatureMax = 85f;

        private readonly IMateriel _mat;
        private readonly Func<double, bool> _attendre; // renvoie false si on demande l'arrêt
        private readonly Action<float> _avancement;

        public Verification(IMateriel mat, Func<double, bool> attendre, Action<float> avancement)
        {
            _mat = mat;
            _attendre = attendre;
            _avancement = avancement;
        }

        public ResultatVerification Lancer()
        {
            var resultat = new ResultatVerification();
            List<string> sorties = _mat.Sorties.Select(s => s.Id).ToList();
            try
            {
                foreach (string id in sorties) _mat.Regler(id, 100);
                _avancement(0.02f);
                if (!Patienter(7, null, resultat)) return resultat;

                Dictionary<string, float> reference = Mesurer();
                if (reference.Count == 0)
                {
                    resultat.Terminee = true;
                    return resultat;
                }

                var pris = new Dictionary<string, float>();
                for (int i = 0; i < sorties.Count; i++)
                {
                    string id = sorties[i];
                    _mat.Regler(id, VitesseEssai);
                    if (!Patienter(7, reference, resultat)) return resultat;

                    Dictionary<string, float> apres = Mesurer();
                    string meilleur = null;
                    float baisse = 0;
                    foreach (KeyValuePair<string, float> r in reference)
                    {
                        float maintenant;
                        apres.TryGetValue(r.Key, out maintenant);
                        float b = (r.Value - maintenant) / r.Value;
                        if (b > baisse)
                        {
                            baisse = b;
                            meilleur = r.Key;
                        }
                    }

                    if (meilleur != null && baisse >= BaisseMini)
                    {
                        float deja;
                        if (!pris.TryGetValue(meilleur, out deja) || baisse > deja)
                        {
                            resultat.Ventilos.RemoveAll(v => v.IdTours == meilleur);
                            pris[meilleur] = baisse;
                            resultat.Ventilos.Add(new ReglageVentilo
                            {
                                Id = id,
                                IdTours = meilleur,
                                Repond = true,
                                ToursMax = reference[meilleur]
                            });
                        }
                    }

                    _mat.Regler(id, 100);
                    _avancement(0.1f + 0.88f * (i + 1) / sorties.Count);
                    if (meilleur != null && baisse >= BaisseMini && !Patienter(4, null, resultat)) return resultat;
                }

                // Les ventilos qui tournent mais que rien ne commande.
                foreach (KeyValuePair<string, float> r in reference)
                    if (!pris.ContainsKey(r.Key))
                        resultat.Ventilos.Add(new ReglageVentilo { Id = r.Key, IdTours = r.Key, Repond = false, ToursMax = r.Value });

                resultat.Terminee = true;
                return resultat;
            }
            finally
            {
                foreach (string id in sorties)
                {
                    try { _mat.RendreAuBios(id); }
                    catch (Exception e) { Journal.Ecrire("Retour au BIOS impossible pour " + id, e); }
                }

                _avancement(1f);
            }
        }

        private Dictionary<string, float> Mesurer()
        {
            return _mat.Tours.Where(t => !t.Graphique && t.Tours.HasValue && t.Tours.Value >= 200)
                .GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First().Tours.Value);
        }

        /// <summary>Attend en surveillant la température. S'arrête plus tôt si un ventilo a déjà nettement ralenti.</summary>
        private bool Patienter(int secondes, Dictionary<string, float> reference, ResultatVerification resultat)
        {
            for (int s = 0; s < secondes; s++)
            {
                if (!_attendre(1.0))
                {
                    resultat.Arret = Langue.T("Vérification arrêtée. Les ventilos sont revenus au réglage du BIOS.");
                    return false;
                }

                _mat.Lire();
                CapteurTemp cpu = Choix.Processeur(_mat.Temperatures);
                if (cpu != null && cpu.Valeur >= TemperatureMax)
                {
                    resultat.Arret = Langue.T("Le processeur est déjà trop chaud pour faire l'essai. Ferme tes jeux, attends un peu et recommence.");
                    return false;
                }

                if (reference != null && s >= 2)
                {
                    Dictionary<string, float> m = Mesurer();
                    foreach (KeyValuePair<string, float> r in reference)
                    {
                        float v;
                        m.TryGetValue(r.Key, out v);
                        if ((r.Value - v) / r.Value >= BaisseNette) return true;
                    }
                }
            }

            return true;
        }
    }

    // ------------------------------------------------------------------
    // Pilotage : applique le mode choisi, une fois par seconde
    // ------------------------------------------------------------------

    internal sealed class Pilotage
    {
        private readonly IMateriel _mat;
        private readonly Dictionary<string, Regulateur> _regulateurs = new Dictionary<string, Regulateur>();
        private readonly Dictionary<string, float> _applique = new Dictionary<string, float>();
        private readonly Dictionary<string, int> _ecarts = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _arrets = new Dictionary<string, int>();
        private float _sansTemperature;
        private int _reprises;

        public Pilotage(IMateriel mat)
        {
            _mat = mat;
        }

        /// <summary>Message à montrer à l'utilisateur, ou null si tout va bien.</summary>
        public string Avertissement { get; private set; }

        public bool Actif { get { return _applique.Count > 0; } }

        public IEnumerable<string> SortiesTenues { get { return _applique.Keys.ToList(); } }

        public float? Applique(string id)
        {
            float p;
            return _applique.TryGetValue(id, out p) ? p : (float?)null;
        }

        public bool EstArrete(string id)
        {
            int n;
            return _arrets.TryGetValue(id, out n) && n >= 6;
        }

        public void Tour(Reglages r, float dt)
        {
            Tour(r, (Mode)r.Mode, dt);
        }

        public void Tour(Reglages r, Mode mode, float dt)
        {
            List<ReglageVentilo> geres = mode == Mode.Bios
                ? new List<ReglageVentilo>()
                : r.Ventilos.Where(v => v.Repond && v.Gere && _mat.Sorties.Any(s => s.Id == v.Id)).ToList();

            // Rendre au BIOS ce qu'on ne règle plus.
            foreach (string id in _applique.Keys.Where(k => geres.All(g => g.Id != k)).ToList()) Rendre(id);

            if (geres.Count == 0)
            {
                Avertissement = null;
                _sansTemperature = 0;
                return;
            }

            CapteurTemp capteurCpu = Choix.Processeur(_mat.Temperatures);
            CapteurTemp capteurGpu = Choix.CarteGraphique(_mat.Temperatures);
            float? cpu = capteurCpu == null ? null : capteurCpu.Valeur;
            float? gpu = capteurGpu == null ? null : capteurGpu.Valeur;

            if (!cpu.HasValue)
            {
                // Sans la température du processeur, on ne pilote pas à l'aveugle.
                _sansTemperature += dt;
                if (_sansTemperature >= 5)
                {
                    RendreTout();
                    Avertissement = Langue.T("Je ne lis plus la température du processeur. Le BIOS a repris les ventilos.");
                }

                return;
            }

            _sansTemperature = 0;
            string alerte = null;

            foreach (ReglageVentilo v in geres)
            {
                IList<PointCourbe> courbe = Courbes.PourVentilo(mode, r, v);
                float temperature;
                switch ((Source)v.Source)
                {
                    case Source.Processeur: temperature = cpu.Value; break;
                    case Source.CarteGraphique: temperature = gpu ?? cpu.Value; break;
                    default: temperature = Math.Max(cpu.Value, gpu ?? 0); break;
                }

                Regulateur reg;
                if (!_regulateurs.TryGetValue(v.Id, out reg)) _regulateurs[v.Id] = reg = new Regulateur();
                float commande = reg.Suivant(temperature, courbe, Courbes.Mini(mode, r, v), dt);
                if (cpu.Value >= Courbes.Urgence) commande = 100f;

                // Un ventilo réglé qui ne tourne plus : on le relance à fond et on prévient.
                CapteurTours tours = _mat.Tours.FirstOrDefault(t => t.Id == v.IdTours);
                int arret;
                _arrets.TryGetValue(v.Id, out arret);
                bool immobile = _applique.ContainsKey(v.Id) && tours != null && (!tours.Tours.HasValue || tours.Tours.Value < 60);
                _arrets[v.Id] = arret = immobile ? arret + 1 : 0;
                if (arret >= 3) commande = 100f;
                if (arret >= 6) alerte = Langue.F("« {0} » ne tourne plus. Vérifie qu'il est branché et que rien ne le bloque.", Nom(v));

                Appliquer(v.Id, (float)Math.Round(commande));
            }

            if (alerte == null && _reprises >= 4)
                alerte = Langue.T("Un autre logiciel règle aussi les ventilos. Ferme-le ou désinstalle-le, sinon ils se gênent.");
            Avertissement = alerte;
        }

        private static string Nom(ReglageVentilo v)
        {
            return string.IsNullOrEmpty(v.Nom) ? Langue.T("Ventilo") : v.Nom;
        }

        private void Appliquer(string id, float pourcent)
        {
            float avant;
            bool deja = _applique.TryGetValue(id, out avant);
            bool forcer = false;

            if (deja)
            {
                // On relit la valeur : si quelqu'un d'autre l'a changée, on la remet.
                SortieVentilo s = _mat.Sorties.FirstOrDefault(x => x.Id == id);
                bool ecart = s != null && (!s.Pourcent.HasValue || Math.Abs(s.Pourcent.Value - avant) > 6);
                int n;
                _ecarts.TryGetValue(id, out n);
                _ecarts[id] = n = ecart ? n + 1 : 0;
                if (n >= 3)
                {
                    forcer = true;
                    _ecarts[id] = 0;
                    _reprises++;
                }
            }

            // On ignore les écarts de 1 % : inaudibles, et ça évite d'écrire sans arrêt.
            // Exception : les deux bouts, pour atteindre vraiment le plancher et les 100 %.
            float ecartVoulu = Math.Abs(avant - pourcent);
            bool bout = pourcent >= 100 || pourcent <= Courbes.Plancher;
            if (deja && !forcer && (ecartVoulu < 1 || (ecartVoulu < 2 && !bout))) return;
            _mat.Regler(id, pourcent);
            _applique[id] = pourcent;
        }

        private void Rendre(string id)
        {
            _mat.RendreAuBios(id);
            _applique.Remove(id);
            _regulateurs.Remove(id);
            _ecarts.Remove(id);
            _arrets.Remove(id);
        }

        public void RendreTout()
        {
            foreach (string id in _applique.Keys.ToList())
            {
                try { Rendre(id); }
                catch (Exception e) { Journal.Ecrire("Retour au BIOS impossible pour " + id, e); }
            }

            _reprises = 0;
        }
    }

    /// <summary>
    /// Empêche les ventilos de la carte graphique de s'arrêter au repos. Au moindre doute (température illisible,
    /// ventilos qui n'obéissent pas), la carte reprend la main : elle sait se refroidir seule.
    /// </summary>
    internal sealed class PilotageGraphique
    {
        private const float Relance = 5, Patience = 16;

        private readonly IMateriel _mat;
        private readonly Dictionary<string, float> _applique = new Dictionary<string, float>();
        private Regulateur _regulateur = new Regulateur();
        private int _demandee;
        private float _sansTemperature, _immobile, _prochaine;
        private bool _note;

        public PilotageGraphique(IMateriel mat)
        {
            _mat = mat;
        }

        /// <summary>Ils n'obéissent pas malgré plusieurs ordres. Oublié dès que l'utilisateur change son réglage.</summary>
        public bool Refuse { get; private set; }

        public bool Actif { get { return _applique.Count > 0; } }

        public IEnumerable<string> SortiesTenues { get { return _applique.Keys.ToList(); } }

        public float? Applique { get { return _applique.Count == 0 ? (float?)null : _applique.Values.Max(); } }

        /// <summary>« vitesse » : la plus basse voulue, en %. Zéro : la carte décide seule.</summary>
        public void Tour(int vitesse, float dt)
        {
            if (vitesse != _demandee)
            {
                _demandee = vitesse;
                Refuse = false;
                _immobile = _prochaine = 0;
            }

            if (vitesse <= 0 || Refuse || _mat.SortiesGraphiques.Count == 0)
            {
                RendreTout();
                return;
            }

            float? t = Temperature();
            if (!t.HasValue)
            {
                _sansTemperature += dt;
                if (_sansTemperature >= 5) RendreTout();
                return;
            }

            _sansTemperature = 0;
            bool obeit = Actif && Obeit(), forcer = false;
            if (obeit || !Actif)
            {
                _immobile = 0;
                _prochaine = Relance;
                if (obeit && !_note)
                {
                    _note = true;
                    Journal.Ecrire("Ventilos de la carte graphique : ils obéissent");
                }
            }
            else
            {
                _immobile += dt;
                if (_immobile >= Patience)
                {
                    RendreTout();
                    Refuse = true;
                    Journal.Ecrire("Ventilos de la carte graphique : ils n'obéissent pas, la carte reprend la main");
                    return;
                }

                // Un autre logiciel, ou le pilote, a pu passer derrière : on répète l'ordre.
                forcer = _immobile >= _prochaine;
                if (forcer) _prochaine += Relance;
            }

            float commande = (float)Math.Round(_regulateur.Suivant(t.Value, Courbes.Graphique(vitesse), vitesse, dt));
            foreach (SortieVentilo s in _mat.SortiesGraphiques)
            {
                float avant;
                bool deja = _applique.TryGetValue(s.Id, out avant);
                bool bout = commande >= 100 || commande <= vitesse;
                float ecart = Math.Abs(avant - commande);
                if (deja && !forcer && (ecart < 1 || (ecart < 2 && !bout))) continue;
                _applique[s.Id] = commande; // avant d'écrire : si l'écriture échoue, on pensera quand même à rendre la main
                _mat.Regler(s.Id, commande);
            }
        }

        /// <summary>
        /// Ils tournent, et pas nettement moins vite que demandé. Certains pilotes NVIDIA acceptent l'ordre et restent à 30 % :
        /// une carte qui chauffe ne doit pas rester comme ça.
        /// </summary>
        private bool Obeit()
        {
            if (!_mat.Tours.Any(x => x.Graphique && x.Tours >= 60)) return false;
            foreach (SortieVentilo s in _mat.SortiesGraphiques)
            {
                float voulu;
                if (s.Pourcent > 0 && _applique.TryGetValue(s.Id, out voulu) && s.Pourcent < voulu - 15) return false;
            }

            return true;
        }

        private float? Temperature()
        {
            List<float> t = _mat.Temperatures.Where(c => c.Famille == Famille.CarteGraphique && c.Rang == 0 && c.Nom == "GPU Core" && c.Valeur > 5 && c.Valeur < 115)
                .Select(c => c.Valeur.Value).ToList();
            return t.Count == 0 ? (float?)null : t.Max();
        }

        public void RendreTout()
        {
            foreach (string id in _applique.Keys.ToList())
            {
                try { _mat.RendreAuBios(id); }
                catch (Exception e) { Journal.Ecrire("Retour à la carte graphique impossible pour " + id, e); }
                _applique.Remove(id);
            }

            _regulateur = new Regulateur();
            _immobile = _prochaine = 0;
        }
    }
}
