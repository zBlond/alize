using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace Alize
{
    /// <summary>
    /// Lit et règle le vrai matériel avec LibreHardwareMonitor (licence MPL 2.0).
    /// Les ventilos de la carte graphique sont laissés à son pilote, sauf si l'utilisateur veut qu'ils tournent toujours (NVIDIA seulement).
    /// </summary>
    internal sealed class LecteurLhm : IMateriel
    {
        internal enum Quoi { Tout, CarteMere, CarteGraphique }

        private readonly Quoi _quoi;
        private readonly Dictionary<string, ISensor> _reglables = new Dictionary<string, ISensor>();
        private Computer _pc;
        private readonly HashSet<string> _pannes = new HashSet<string>(); // déjà notées dans le journal
        private DateTime _prochainStockage = DateTime.MinValue;
        private bool _aBatterie;
        private float? _capacite;

        public LecteurLhm(Quoi quoi = Quoi.Tout)
        {
            _quoi = quoi;
            Infos = new InfosPc();
            Temperatures = new List<CapteurTemp>();
            Tours = new List<CapteurTours>();
            Sorties = new List<SortieVentilo>();
            SortiesGraphiques = new List<SortieVentilo>();
            Details = new DetailsPc();
            Disques = new List<Disque>();
        }

        public InfosPc Infos { get; private set; }
        public IList<CapteurTemp> Temperatures { get; private set; }
        public IList<CapteurTours> Tours { get; private set; }
        public IList<SortieVentilo> Sorties { get; private set; }
        public IList<SortieVentilo> SortiesGraphiques { get; private set; }
        public DetailsPc Details { get; private set; }
        public IList<Disque> Disques { get; private set; }
        public EtatBatterie Batterie { get; private set; }
        private readonly PuissanceWindows _puissance = new PuissanceWindows();
        public IPuissance Puissance { get { return _puissance; } }

        public void Ouvrir()
        {
            // La mémoire et les hubs USB restent fermés : on n'en a pas besoin,
            // et ça évite les conflits avec les logiciels d'éclairage.
            // Chaque famille s'ouvre à part : si l'une plante, les autres marchent quand même.
            _pc = new Computer(new ReglagesPrudents());
            _pc.Open();
            if (_quoi != Quoi.CarteGraphique) Essayer("la carte mère", () => _pc.IsMotherboardEnabled = true);
            if (_quoi != Quoi.CarteMere) Essayer("la carte graphique", () => _pc.IsGpuEnabled = true);
            if (_quoi == Quoi.Tout)
            {
                Essayer("le processeur", () => _pc.IsCpuEnabled = true);
                Essayer("le stockage", () => _pc.IsStorageEnabled = true);
                Essayer("la batterie", () =>
                {
                    System.Windows.Forms.BatteryChargeStatus b = System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus;
                    _aBatterie = b != System.Windows.Forms.BatteryChargeStatus.Unknown && (b & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0;
                    if (_aBatterie) _pc.IsBatteryEnabled = true;
                });
            }

            if (_pc.Hardware.Count == 0) throw new InvalidOperationException("aucun matériel reconnu");
            Lire();
            RemplirInfos();
        }

        private void Essayer(string quoi, Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                if (_pannes.Add(quoi)) Journal.Ecrire("Lecture impossible pour " + quoi, e);
            }
        }

        public void Lire()
        {
            bool stockage = DateTime.UtcNow >= _prochainStockage;
            if (stockage) _prochainStockage = DateTime.UtcNow.AddSeconds(30);

            var temperatures = new List<CapteurTemp>();
            var tours = new List<CapteurTours>();
            var sorties = new List<SortieVentilo>();
            var graphiques = new List<SortieVentilo>();
            var details = new DetailsPc();
            var disques = new List<Disque>();

            foreach (IHardware materiel in _pc.Hardware)
            {
                IHardware h = materiel;
                Essayer(h.Name, () => LireMateriel(h, stockage, temperatures, tours, sorties, graphiques, details, disques));
            }

            Temperatures = temperatures;
            Tours = tours;
            Sorties = sorties;
            SortiesGraphiques = graphiques;
            Details = details;
            Disques = disques;
            if (_aBatterie) Essayer("la batterie", LireBatterie);
        }

        /// <summary>La charge vient de Windows, l'usure vient de la batterie elle-même.</summary>
        private void LireBatterie()
        {
            System.Windows.Forms.PowerStatus p = System.Windows.Forms.SystemInformation.PowerStatus;
            Batterie = new EtatBatterie
            {
                Niveau = p.BatteryLifePercent >= 0 && p.BatteryLifePercent <= 1 ? p.BatteryLifePercent * 100 : (float?)null,
                Branchee = p.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online,
                EnCharge = (p.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.Charging) != 0,
                Minutes = p.BatteryLifeRemaining > 0 ? p.BatteryLifeRemaining / 60f : (float?)null,
                Capacite = _capacite
            };
        }

        private static float? Valeur(IHardware h, SensorType type, params string[] noms)
        {
            foreach (string nom in noms)
            {
                ISensor s = h.Sensors.FirstOrDefault(x => x.SensorType == type && x.Name == nom && x.Value.HasValue);
                if (s != null) return s.Value;
            }

            return null;
        }

        private void LireMateriel(IHardware h, bool stockage, List<CapteurTemp> temperatures, List<CapteurTours> tours, List<SortieVentilo> sorties,
            List<SortieVentilo> graphiques, DetailsPc details, List<Disque> disques)
        {
            switch (h.HardwareType)
            {
                case HardwareType.Motherboard:
                    h.Update();
                    foreach (IHardware puce in h.SubHardware)
                    {
                        puce.Update();
                        LireCarteMere(puce, temperatures, tours, sorties);
                    }

                    break;

                case HardwareType.Cpu:
                    h.Update();
                    AjouterTemperatures(h, Famille.Processeur, 0, temperatures);
                    if (!details.ChargeCpu.HasValue) details.ChargeCpu = Valeur(h, SensorType.Load, "CPU Total");
                    if (!details.MhzCpu.HasValue)
                        details.MhzCpu = h.Sensors.Where(s => s.SensorType == SensorType.Clock && s.Value.HasValue && s.Value > 100 && s.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
                            .Select(s => s.Value).DefaultIfEmpty(null).Max();
                    if (!details.WattsCpu.HasValue) details.WattsCpu = Valeur(h, SensorType.Power, "CPU Package", "Package");
                    break;

                case HardwareType.GpuNvidia:
                case HardwareType.GpuAmd:
                case HardwareType.GpuIntel:
                    h.Update();
                    int rang = h.HardwareType == HardwareType.GpuNvidia ? 0 : h.HardwareType == HardwareType.GpuAmd ? 1 : 2;
                    AjouterTemperatures(h, Famille.CarteGraphique, rang, temperatures);
                    if (rang < details.Rang)
                    {
                        // Avec deux cartes, on montre la vraie, pas celle du processeur.
                        details.Rang = rang;
                        details.ChargeGpu = Valeur(h, SensorType.Load, "GPU Core", "D3D 3D");
                        details.WattsGpu = Valeur(h, SensorType.Power, "GPU Package", "GPU Core", "GPU Power");
                        details.MemoireGpu = Valeur(h, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used") / 1024f;
                        details.MemoireGpuTotale = Valeur(h, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total") / 1024f;
                    }

                    foreach (ISensor s in h.Sensors.Where(s => s.SensorType == SensorType.Fan))
                        tours.Add(new CapteurTours { Id = s.Identifier.ToString(), Nom = "Carte graphique", Tours = s.Value, Graphique = true });

                    if (h.HardwareType != HardwareType.GpuNvidia) break;
                    foreach (ISensor s in h.Sensors.Where(s => s.SensorType == SensorType.Control && s.Control != null))
                    {
                        string id = s.Identifier.ToString();
                        graphiques.Add(new SortieVentilo { Id = id, Nom = s.Name, Pourcent = s.Value });
                        _reglables[id] = s;
                    }

                    break;

                case HardwareType.Battery:
                    if (!stockage) break;
                    h.Update();
                    float? usure = Valeur(h, SensorType.Level, "Degradation Level");
                    if (usure.HasValue && usure < 95) _capacite = Courbes.Borner(100 - usure.Value, 5, 100);
                    break;

                case HardwareType.Storage:
                    if (stockage) h.Update();
                    AjouterTemperatures(h, Famille.Stockage, 0, temperatures);
                    float? degres = Valeur(h, SensorType.Temperature, "Composite Temperature", "Temperature", "Temperature #1");
                    float? vie = Valeur(h, SensorType.Level, "Life", "Remaining Life");
                    disques.Add(new Disque
                    {
                        Nom = Nettoyer(h.Name),
                        Temperature = degres > 0 ? degres : null,
                        Vie = vie > 0 && vie <= 100 ? vie : null
                    });
                    break;
            }
        }

        private void LireCarteMere(IHardware puce, List<CapteurTemp> temperatures, List<CapteurTours> tours, List<SortieVentilo> sorties)
        {
            AjouterTemperatures(puce, Famille.CarteMere, 0, temperatures);
            foreach (ISensor s in puce.Sensors)
            {
                string id = s.Identifier.ToString();
                if (s.SensorType == SensorType.Fan)
                {
                    tours.Add(new CapteurTours { Id = id, Nom = s.Name, Tours = s.Value });
                }
                else if (s.SensorType == SensorType.Control && s.Control != null)
                {
                    sorties.Add(new SortieVentilo { Id = id, Nom = s.Name, Pourcent = s.Value });
                    _reglables[id] = s;
                }
            }
        }

        private static void AjouterTemperatures(IHardware h, Famille famille, int rang, List<CapteurTemp> liste)
        {
            foreach (ISensor s in h.Sensors)
            {
                if (s.SensorType != SensorType.Temperature || !Choix.EstVraieTemperature(s.Name)) continue;
                liste.Add(new CapteurTemp
                {
                    Id = s.Identifier.ToString(),
                    Nom = s.Name,
                    Materiel = Nettoyer(h.Name),
                    Famille = famille,
                    Rang = rang,
                    Valeur = s.Value
                });
            }
        }

        private void RemplirInfos()
        {
            var i = new InfosPc();
            foreach (IHardware h in _pc.Hardware)
            {
                switch (h.HardwareType)
                {
                    case HardwareType.Motherboard:
                        i.Carte = Nettoyer(h.Name);
                        i.Puces = string.Join(", ", h.SubHardware.Select(s => s.Name).ToArray());
                        break;
                    case HardwareType.Cpu:
                        if (i.Processeur.Length == 0) i.Processeur = Nettoyer(h.Name);
                        break;
                    case HardwareType.GpuNvidia:
                        i.CarteGraphique = Nettoyer(h.Name);
                        break;
                    case HardwareType.GpuAmd:
                    case HardwareType.GpuIntel:
                        if (i.CarteGraphique.Length == 0) i.CarteGraphique = Nettoyer(h.Name);
                        break;
                }
            }

            try
            {
                if (_pc.SMBios != null && _pc.SMBios.Board != null)
                {
                    i.Fabricant = Nettoyer(_pc.SMBios.Board.ManufacturerName);
                    string produit = Nettoyer(_pc.SMBios.Board.ProductName);
                    if (produit.Length > 0) i.Carte = produit;
                }
            }
            catch (Exception e)
            {
                Journal.Ecrire("Nom de la carte mère illisible", e);
            }

            Infos = i;
        }

        private static string Nettoyer(string nom)
        {
            string n = (nom ?? "").Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Trim();
            while (n.Contains("  ")) n = n.Replace("  ", " ");
            return n;
        }

        public void Regler(string idSortie, float pourcent)
        {
            ISensor s;
            if (!_reglables.TryGetValue(idSortie, out s) || s.Control == null) return;
            float v = Courbes.Borner(pourcent, Courbes.Plancher, 100f);

            // La bibliothèque n'écrit rien si la valeur ne change pas : on la décale d'un cheveu pour forcer l'écriture.
            if (s.Control.ControlMode == ControlMode.Software && Math.Abs(s.Control.SoftwareValue - v) < 0.01f)
                v += v < 99f ? 0.45f : -0.45f;
            s.Control.SetSoftware(v);
        }

        public void RendreAuBios(string idSortie)
        {
            ISensor s;
            if (!_reglables.TryGetValue(idSortie, out s) || s.Control == null) return;
            IControl c = s.Control;
            if (SortieVentilo.EstGraphique(idSortie))
            {
                c.SetDefault(); // vaut aussi pour le gardien, qui rend une carte prise par l'appli disparue
                return;
            }

            if (c.ControlMode != ControlMode.Software) return; // jamais pris, donc rien à rendre

            // La bibliothèque abandonne sans prévenir si un autre logiciel occupe la puce à cet instant.
            // On rend donc la main deux fois : la seconde rattrape la première.
            float derniere = c.SoftwareValue;
            c.SetDefault();
            Thread.Sleep(20);
            c.SetSoftware(derniere);
            c.SetDefault();
        }

        public void Fermer()
        {
            if (_pc == null) return;
            _pc.Close(); // remet aussi toutes les prises au réglage du BIOS
            _pc = null;
        }

        /// <summary>
        /// Quand la bibliothèque prend un ventilo, elle écrit d'abord sa dernière valeur connue, soit 0 % au départ.
        /// Ici on lui fait croire que c'était 100 % : si l'écriture suivante se perd, le ventilo reste à fond, pas à l'arrêt.
        /// </summary>
        private sealed class ReglagesPrudents : ISettings
        {
            public bool Contains(string name) { return false; }
            public void SetValue(string name, string value) { }
            public void Remove(string name) { }

            public string GetValue(string name, string value)
            {
                return name.EndsWith("/control/value", StringComparison.Ordinal) ? "100" : value;
            }
        }
    }
}
