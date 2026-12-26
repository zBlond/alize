using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Alize
{
    internal sealed class EcranSimule : IEcran
    {
        public string Jeu;
        public string Programme { get { return Jeu == null ? "" : Jeu.ToLowerInvariant(); } }

        public string PleinEcran(out bool lecteur)
        {
            lecteur = false;
            return Jeu;
        }
    }

    /// <summary>Les modes d'alimentation d'un faux Windows.</summary>
    internal sealed class PuissanceSimulee : IPuissance
    {
        public readonly Dictionary<string, uint[]> Plans = new Dictionary<string, uint[]>
        {
            { "381b4222-f694-41f0-9685-ff5bb260df2e", new uint[] { 2, 2 } }, { "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", new uint[] { 1, 4 } }
        };
        public string Courant = "381b4222-f694-41f0-9685-ff5bb260df2e";
        public bool Sourd;       // refuse d'écrire
        public bool Ignore;      // dit oui, mais le processeur continue
        public int Ecritures;

        public bool Bride { get { return !Ignore && Plans[Courant][0] == 0; } }
        public string Plan() { return Courant; }
        public float? Base { get { return 3300; } }
        public bool Reprendre(string plan) { return true; }

        public uint? Lire(string plan, bool secteur)
        {
            return Plans.ContainsKey(plan) ? Plans[plan][secteur ? 0 : 1] : (uint?)null;
        }

        public bool Ecrire(string plan, bool secteur, uint valeur)
        {
            if (Sourd) return false;
            Ecritures++;
            Plans[plan][secteur ? 0 : 1] = valeur;
            return true;
        }
    }

    internal sealed class ChargeSimulee : ICharge
    {
        private readonly MaterielSimule _m;

        public ChargeSimulee(MaterielSimule m)
        {
            _m = m;
        }

        public void Demarrer()
        {
            _m.AFond = true;
        }

        public void Arreter()
        {
            _m.AFond = false;
        }
    }

    /// <summary>
    /// Faux PC pour les essais : une carte à 6 prises annoncées mais 2 ventilos branchés,
    /// comme les petites cartes Gigabyte. Lancer « Alize.exe --demo » pour l'utiliser.
    /// </summary>
    internal sealed class MaterielSimule : IMateriel
    {
        internal sealed class VentiloSimule
        {
            public int Sortie;        // -1 : branché sur une prise que rien ne commande
            public float ToursMax;
            public float Tours;
            public bool Bloque;
        }

        private readonly Random _hasard = new Random(7);
        private readonly bool _tempsReel;
        private readonly float?[] _commandes;
        private DateTime _derniere;
        private double _temps;

        public float Cpu = 46;
        public float Gpu = 42;
        public float? CpuForce;
        public bool SansCpu;
        public float ChaleurCpu = 0.25f;
        public bool Joue;       // un jeu tourne
        public bool AFond;      // le test de refroidissement tourne
        public bool Intrus; // un autre logiciel écrase nos réglages
        public readonly List<VentiloSimule> Ventilos = new List<VentiloSimule>();
        public readonly List<string> Ecritures = new List<string>();
        public float PlusPetiteCommande = 100;
        public float? CommandeGraphique;   // null : la carte décide
        public bool GraphiqueSourd;        // dit oui, mais ses ventilos ne démarrent pas
        public float? GraphiqueCoince;     // tourne toujours à cette vitesse, quoi qu'on demande
        public bool SansReglageGraphique, SansGpu;
        public float ToursGraphique;

        public MaterielSimule(bool tempsReel, int sorties = 6)
        {
            _tempsReel = tempsReel;
            _commandes = new float?[sorties];
            Ventilos.Add(new VentiloSimule { Sortie = 0, ToursMax = 1850, Tours = 900 });
            Ventilos.Add(new VentiloSimule { Sortie = 1, ToursMax = 1700, Tours = 780 });
            Temperatures = new List<CapteurTemp>();
            Tours = new List<CapteurTours>();
            Sorties = new List<SortieVentilo>();
            SortiesGraphiques = new List<SortieVentilo>();
            Details = new DetailsPc();
            Disques = new List<Disque>
            {
                new Disque { Nom = "SSD NVMe 1 To", Temperature = 41, Vie = 97 },
                new Disque { Nom = "Disque dur 2 To", Temperature = 33 }
            };
            Infos = new InfosPc
            {
                Fabricant = "Gigabyte Technology Co., Ltd.",
                Carte = "H410M H V2",
                Processeur = "Intel Core i5-10400F",
                CarteGraphique = "NVIDIA GeForce RTX 5060 Ti",
                Puces = "ITE IT8689E"
            };
        }

        /// <summary>PC sans rien de visible : ni ventilo, ni disque, ni détails.</summary>
        public void Deshabiller()
        {
            Ventilos.Clear();
            Disques.Clear();
            _sansDetails = true;
        }

        /// <summary>PC très garni, pour voir ce que deviennent les longues listes.</summary>
        public void Remplir()
        {
            for (int i = 2; i < _commandes.Length; i++) Ventilos.Add(new VentiloSimule { Sortie = i, ToursMax = 1400 + 90 * i, Tours = 700 });
            Disques.Add(new Disque { Nom = "Samsung SSD 990 PRO with Heatsink 4TB", Temperature = 52, Vie = 100 });
            Disques.Add(new Disque { Nom = "WDC WD40EZAX-00C8UB0", Temperature = 36 });
            Disques.Add(new Disque { Nom = "Crucial BX500", Vie = 71 });
        }

        /// <summary>Un portable : ses ventilos ne se voient pas, mais il a une batterie.</summary>
        public void EnPortable()
        {
            Ventilos.Clear();
            Disques.Clear();
            Disques.Add(new Disque { Nom = "WDC PC SN730 SDBPNTY-512G-1101", Temperature = 41, Vie = 97 });
            Batterie = new EtatBatterie { Niveau = 80, Capacite = 87, Branchee = true };
            Infos.Processeur = "AMD Ryzen 5 5600H with Radeon Graphics";
            Infos.CarteGraphique = "NVIDIA GeForce RTX 3060 Laptop GPU";
            _portable = true;
        }

        private bool _sansDetails, _portable;

        public InfosPc Infos { get; private set; }
        public IList<CapteurTemp> Temperatures { get; private set; }
        public IList<CapteurTours> Tours { get; private set; }
        public IList<SortieVentilo> Sorties { get; private set; }
        public IList<SortieVentilo> SortiesGraphiques { get; private set; }
        public DetailsPc Details { get; private set; }
        public IList<Disque> Disques { get; private set; }
        public EtatBatterie Batterie { get; set; }
        public readonly PuissanceSimulee Alimentation = new PuissanceSimulee();
        public IPuissance Puissance { get { return Alimentation; } }

        public float? Commande(int i)
        {
            return _commandes[i];
        }

        public void Ouvrir()
        {
            _derniere = DateTime.UtcNow;
            if (_tempsReel)
                for (int i = 0; i < 40; i++) Avancer(1);
            Lire();
        }

        public void Avancer(double dt)
        {
            _temps += dt;
            float bios = Courbes.Borner(35 + (Cpu - 40) * 1.3f, 35, 100);
            float somme = 0;
            foreach (VentiloSimule v in Ventilos)
            {
                float? c = v.Sortie >= 0 && v.Sortie < _commandes.Length ? _commandes[v.Sortie] : null;
                float p = v.Bloque ? 0 : c ?? (v.Sortie < 0 ? 100 : bios);
                float vise = v.ToursMax * (0.12f + 0.88f * p / 100f) * (v.Bloque ? 0 : 1);
                v.Tours += (vise - v.Tours) * (1 - (float)Math.Exp(-dt / 1.3));
                somme += p;
            }

            float air = Ventilos.Count == 0 ? 0.5f : somme / Ventilos.Count / 100f;
            float base_ = AFond ? Math.Max(0.62f, ChaleurCpu) : Joue ? Math.Max(0.45f, ChaleurCpu) : ChaleurCpu;
            float charge = base_ + (_tempsReel ? 0.12f * (float)Math.Sin(_temps / 23) + 0.05f * (float)Math.Sin(_temps / 5.3) : 0);
            float viseCpu = 32 + 85 * charge * (1.5f - air);
            Cpu += (viseCpu - Cpu) * (1 - (float)Math.Exp(-dt / 9));
            float chargeGpu = (Joue ? 0.78f : 0.12f) + (_tempsReel ? 0.08f * (float)Math.Sin(_temps / 31) : 0);
            float viseGpu = 36 + 44 * chargeGpu;
            Details = new DetailsPc
            {
                ChargeCpu = Courbes.Borner(AFond ? 100 : charge * 90, 1, 100),
                WattsCpu = 9 + 78 * charge,
                MhzCpu = Alimentation.Bride ? 3290 : 3300 + 900 * charge,
                ChargeGpu = Courbes.Borner(chargeGpu * 100, 0, 100),
                WattsGpu = 11 + 165 * chargeGpu,
                MemoireGpu = Joue ? 6.9f : 1.3f,
                MemoireGpuTotale = 8
            };
            if (_sansDetails) Details = new DetailsPc();
            Gpu += (viseGpu - Gpu) * (1 - (float)Math.Exp(-dt / 14));
            if (CpuForce.HasValue) Cpu = CpuForce.Value;
            float viseTours = CommandeGraphique.HasValue && !GraphiqueSourd ? 31 * (GraphiqueCoince ?? CommandeGraphique.Value) : Gpu > 50 ? 1240 : 0;
            ToursGraphique += (viseTours - ToursGraphique) * (1 - (float)Math.Exp(-dt / 1.5));
            if (ToursGraphique < 40) ToursGraphique = 0;
        }

        public void Lire()
        {
            if (_tempsReel)
            {
                DateTime m = DateTime.UtcNow;
                Avancer(Math.Min(5, (m - _derniere).TotalSeconds));
                _derniere = m;
            }

            float bruit = (float)(_hasard.NextDouble() - 0.5);
            var t = new List<CapteurTemp>();
            if (!SansCpu)
            {
                t.Add(Temp("/intelcpu/0/temperature/0", "CPU Core #1", Infos.Processeur, Famille.Processeur, Cpu - 2 + bruit));
                t.Add(Temp("/intelcpu/0/temperature/6", "CPU Package", Infos.Processeur, Famille.Processeur, Cpu + bruit));
            }

            if (!SansGpu) t.Add(Temp("/gpu-nvidia/0/temperature/0", "GPU Core", Infos.CarteGraphique, Famille.CarteGraphique, Gpu));
            t.Add(Temp("/lpc/it8689e/0/temperature/0", "Temperature #1", "ITE IT8689E", Famille.CarteMere, 34 + bruit * 0.4f));
            t.Add(Temp("/lpc/it8689e/0/temperature/1", "Temperature #2", "ITE IT8689E", Famille.CarteMere, 45));
            t.Add(Temp("/lpc/it8689e/0/temperature/2", "Temperature #3", "ITE IT8689E", Famille.CarteMere, Cpu - 1));
            t.Add(Temp("/lpc/it8689e/0/temperature/5", "Temperature #6", "ITE IT8689E", Famille.CarteMere, -55));
            t.Add(Temp("/nvme/0/temperature/0", "Composite Temperature", "SSD NVMe 1 To", Famille.Stockage, 41));
            t.Add(Temp("/hdd/1/temperature/0", "Temperature", "Disque dur 2 To", Famille.Stockage, 33));
            Temperatures = t;

            var tours = new List<CapteurTours>();
            for (int i = 0; i < Ventilos.Count; i++)
                tours.Add(new CapteurTours { Id = "/lpc/it8689e/0/fan/" + i, Nom = "Fan #" + (i + 1), Tours = (float)Math.Round(Ventilos[i].Tours + bruit * 14) });
            for (int i = Ventilos.Count; i < _commandes.Length; i++)
                tours.Add(new CapteurTours { Id = "/lpc/it8689e/0/fan/" + i, Nom = "Fan #" + (i + 1), Tours = 0 });
            tours.Add(new CapteurTours { Id = "/gpu-nvidia/0/fan/1", Nom = "Carte graphique", Tours = (float)Math.Round(ToursGraphique), Graphique = true });
            Tours = tours;
            SortiesGraphiques = SansReglageGraphique ? new List<SortieVentilo>()
                : new List<SortieVentilo> { new SortieVentilo { Id = "/gpu-nvidia/0/control/1", Nom = "GPU Fan", Pourcent = (float)Math.Round(ToursGraphique / 31) } };

            Sorties = _commandes.Select((c, i) => new SortieVentilo
            {
                Id = "/lpc/it8689e/0/control/" + i,
                Nom = "Fan #" + (i + 1),
                Pourcent = Intrus && c.HasValue ? 20 : c
            }).ToList();
        }

        private static CapteurTemp Temp(string id, string nom, string materiel, Famille f, float v)
        {
            return new CapteurTemp { Id = id, Nom = nom, Materiel = materiel, Famille = f, Valeur = v };
        }

        private static int Indice(string id)
        {
            return int.Parse(id.Substring(id.LastIndexOf('/') + 1));
        }

        public void Regler(string idSortie, float pourcent)
        {
            if (SortieVentilo.EstGraphique(idSortie))
            {
                CommandeGraphique = pourcent;
                Ecritures.Add("carte=" + Math.Round(pourcent));
                return;
            }

            int i = Indice(idSortie);
            _commandes[i] = pourcent;
            PlusPetiteCommande = Math.Min(PlusPetiteCommande, pourcent);
            Ecritures.Add(i + "=" + Math.Round(pourcent));
        }

        public void RendreAuBios(string idSortie)
        {
            if (SortieVentilo.EstGraphique(idSortie))
            {
                CommandeGraphique = null;
                Ecritures.Add("carte=auto");
                return;
            }

            int i = Indice(idSortie);
            _commandes[i] = null;
            Ecritures.Add(i + "=bios");
        }

        public void Fermer()
        {
            for (int i = 0; i < _commandes.Length; i++) _commandes[i] = null;
            CommandeGraphique = null;
        }
    }

    /// <summary>Sept jours de mesures inventées pour la démonstration : soirées de jeu, nuits éteintes.</summary>
    internal static class DonneesSimulees
    {
        public static void Remplir(bool poussiere)
        {
            Directory.CreateDirectory(Dossiers.Donnees);
            foreach (string f in new[] { Dossiers.Historique, Dossiers.Parties, Dossiers.Poussiere }) File.Delete(f);

            var h = new Random(11);
            DateTime maintenant = DateTime.UtcNow;
            long fin = Historique.MinuteDe(maintenant);
            var lignes = new List<string>();
            float cpu = 40, gpu = 36;
            for (long m = fin - Historique.MinutesGardees + 5; m < fin; m++)
            {
                DateTime t = Historique.HeureDe(m).ToLocalTime();
                int heure = t.Hour;
                bool allume = heure >= 9 && heure < 23 || fin - m < 95;
                if (!allume) continue;
                bool joue = heure >= 20 && t.DayOfWeek != DayOfWeek.Tuesday || heure == 15 && (int)t.DayOfWeek % 3 == 0 || fin - m < 62 && fin - m > 14;
                float viseCpu = joue ? 68 : 41 + 5 * (float)Math.Sin(m / 37.0), viseGpu = joue ? 71 : 38 + 2 * (float)Math.Sin(m / 53.0);
                cpu += (viseCpu - cpu) * 0.25f + (float)(h.NextDouble() - 0.5) * 3f;
                gpu += (viseGpu - gpu) * 0.18f + (float)(h.NextDouble() - 0.5) * 1.6f;
                lignes.Add(string.Format(CultureInfo.InvariantCulture, "{0};{1:0.0};{2:0.0};{3:0.0};{4:0.0};{5:0.0}", m, cpu, gpu, 33 + cpu / 25, 38 + gpu / 18, joue ? 71 : 42));
            }

            File.WriteAllLines(Dossiers.Historique, lignes.ToArray());
            Fichiers.EcrireJson(Dossiers.Parties, new List<Bilan>
            {
                new Bilan { Nom = "Mon jeu", Fin = fin - 14, Minutes = 48, CpuMax = 72, CpuMoyen = 66, GpuMax = 74, GpuMoyen = 70, VentilosMoyen = 71 }
            });

            int jours = poussiere ? 14 : 6, aujourdhui = (int)(fin / 1440);
            Fichiers.EcrireJson(Dossiers.Poussiere, Enumerable.Range(0, jours).Select(j => new JourMesure
            {
                Jour = aujourdhui - jours + j, Cle = 2 * (int)Mode.Equilibre, N = 60,
                Somme = 60 * (9 + (poussiere && j >= 7 ? 6.2 : 0) + 0.3 * (h.NextDouble() - 0.5))
            }).ToList());
        }
    }
}
