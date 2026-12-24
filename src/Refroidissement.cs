using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;

namespace Alize
{
    // ------------------------------------------------------------------
    // Test de refroidissement
    // ------------------------------------------------------------------

    /// <summary>Fait travailler le processeur à fond. Remplacé par une version simulée dans les essais.</summary>
    internal interface ICharge
    {
        void Demarrer();
        void Arreter();
    }

    internal sealed class ChargeProcesseur : ICharge
    {
        private volatile bool _stop = true;
        private List<Thread> _fils = new List<Thread>();
        private static double _puits; // empêche le compilateur de supprimer le calcul

        public void Demarrer()
        {
            if (!_stop) return;
            _stop = false;
            _fils = Enumerable.Range(0, Environment.ProcessorCount).Select(i =>
            {
                // Priorité basse : le PC reste utilisable pendant le test.
                var f = new Thread(() => Travailler(i)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Alizé - test " + i };
                f.Start();
                return f;
            }).ToList();
        }

        private void Travailler(int graine)
        {
            double x = 1.0001 + graine * 0.001, y = 0.5, z = 0.25;
            while (!_stop)
            {
                for (int i = 0; i < 200000; i++)
                {
                    x = x * 1.0000001 + y * z;
                    y = Math.Sqrt(Math.Abs(x * y + 0.3)) * 0.7;
                    z = (z + x * 0.0001) / (1.0 + y * 0.01);
                    if (x > 1e6) x = 1.0001;
                }
            }

            _puits = x + y + z;
        }

        public void Arreter()
        {
            _stop = true;
            foreach (Thread f in _fils) f.Join(500);
            _fils.Clear();
        }
    }

    internal enum Verdict { Aucun, TresBon, Bon, Juste, TropChaud, Interrompu }

    /// <summary>Copie de l'état du test, pour l'interface.</summary>
    internal sealed class EtatEssai
    {
        public bool EnCours;
        public float Avancement;   // 0 à 1
        public float? Temperature;
        public Verdict Verdict;
        public float Depart, Max;
        public float Secondes;     // durée de chauffe
        public Mode Mode;
        public bool Portable;
        public EssaiGarde Avant;   // le test d'avant, pour comparer
        public bool Frais;         // fait en mode Frais, sur un portable
        public float Stable;       // moyenne des 45 dernières secondes : c'est elle qui juge un portable
    }

    /// <summary>
    /// Quinze secondes de repos pour noter le point de départ, puis le processeur à fond.
    /// Un PC fixe s'arrête à 90°. Un portable monte souvent à 95° les premières secondes, puis ralentit de lui-même :
    /// on le juge sur la fin du test, et on arrête s'il reste collé à 98°.
    /// </summary>
    internal sealed class EssaiRefroidissement
    {
        public const float DureeRepos = 15f, DureeChauffe = 165f;
        private readonly ICharge _charge;
        private float _temps, _sansMesure, _chaud;
        private float _somme, _sommeFin;
        private int _nombre, _nombreFin;
        private bool _enCharge;

        public readonly EtatEssai Etat = new EtatEssai { EnCours = true };

        public EssaiRefroidissement(ICharge charge, Mode mode, bool portable = false)
        {
            Etat.Portable = portable;
            _charge = charge;
            Etat.Mode = mode;
        }

        /// <summary>Renvoie false quand le test est fini.</summary>
        public bool Tour(float dt, float? cpu)
        {
            if (!Etat.EnCours) return false;
            _temps += dt;
            Etat.Temperature = cpu;
            Etat.Avancement = Math.Min(1, _temps / (DureeRepos + DureeChauffe));

            if (!cpu.HasValue)
            {
                _sansMesure += dt;
                if (_sansMesure >= 4) Finir(Verdict.Interrompu);
                return Etat.EnCours;
            }

            _sansMesure = 0;
            if (_temps < DureeRepos)
            {
                _somme += cpu.Value;
                _nombre++;
                Etat.Depart = _somme / _nombre;
                Etat.Max = Math.Max(Etat.Max, cpu.Value);
                return true;
            }

            if (!_enCharge)
            {
                _enCharge = true;
                Etat.Max = cpu.Value;
                _charge.Demarrer();
            }

            Etat.Max = Math.Max(Etat.Max, cpu.Value);
            Etat.Secondes = _temps - DureeRepos;
            if (_temps >= DureeRepos + DureeChauffe - 45)
            {
                _sommeFin += cpu.Value;
                _nombreFin++;
                Etat.Stable = _sommeFin / _nombreFin;
            }

            float limite = Etat.Portable ? 98f : Courbes.Urgence;
            _chaud = cpu.Value >= limite ? _chaud + dt : 0;
            if (_chaud >= (Etat.Portable ? 10 : 2) || cpu.Value >= limite + (Etat.Portable ? 6 : 5)) Finir(Verdict.TropChaud);
            else if (_temps >= DureeRepos + DureeChauffe) Finir(Etat.Portable ? JugerPortable(Etat.Stable) : Juger(Etat.Max));
            return Etat.EnCours;
        }

        /// <summary>La température qui résume le test, celle qu'on compare d'une fois à l'autre.</summary>
        public static float Resume(EtatEssai e)
        {
            return e.Portable && e.Stable > 0 ? e.Stable : e.Max;
        }

        public static Verdict Juger(float max)
        {
            return max >= Courbes.Urgence ? Verdict.TropChaud : max >= 83 ? Verdict.Juste : max >= 72 ? Verdict.Bon : Verdict.TresBon;
        }

        public static Verdict JugerPortable(float stable)
        {
            return stable >= 97 ? Verdict.TropChaud : stable >= 90 ? Verdict.Juste : stable >= 80 ? Verdict.Bon : Verdict.TresBon;
        }

        public void Interrompre()
        {
            if (Etat.EnCours) Finir(Verdict.Interrompu);
        }

        private void Finir(Verdict v)
        {
            _charge.Arreter();
            Etat.EnCours = false;
            Etat.Verdict = v;
            Etat.Avancement = 1;
        }
    }

    // ------------------------------------------------------------------
    // Suivi de la poussière
    // ------------------------------------------------------------------

    internal enum Poussiere { PasEncoreSur, Propre, ASurveiller, ANettoyer }

    internal sealed class EtatPoussiere
    {
        public Poussiere Avis = Poussiere.PasEncoreSur;
        public float Ecart;      // degrés de plus qu'au début
        public int JoursManquants = 2 * SuiviPoussiere.JoursParPeriode;
        public bool TropVariable;
    }

    [DataContract]
    internal sealed class JourMesure
    {
        [DataMember] public int Jour;
        [DataMember] public int Cle;   // mode et niveau de charge : on ne compare que ce qui est comparable
        [DataMember] public int N;
        [DataMember] public double Somme;
    }

    /// <summary>
    /// Compare les températures d'aujourd'hui à celles du début, à charge et mode égaux.
    /// On retire la température de la carte mère, pour ne pas confondre la poussière avec l'été.
    /// </summary>
    internal sealed class SuiviPoussiere
    {
        public const int JoursParPeriode = 5;
        private const int MinutesParJour = 8;
        private readonly List<JourMesure> _jours;
        private readonly Action<List<JourMesure>> _enregistrer;
        private int _bande = -1;
        private int _stable;
        private long _minute = -1;
        private double _sommeEcart, _sommeCharge;
        private int _nombre;

        public SuiviPoussiere(List<JourMesure> jours, Action<List<JourMesure>> enregistrer)
        {
            _jours = (jours ?? new List<JourMesure>()).Where(j => j != null && j.N > 0 && !double.IsNaN(j.Somme)).ToList();
            _enregistrer = enregistrer;
        }

        /// <summary>Deux niveaux de charge utiles : tranquille et à fond. Entre les deux, ça varie trop.</summary>
        private static int Bande(double charge)
        {
            return charge >= 60 ? 1 : charge <= 25 ? 0 : -1;
        }

        public void Noter(DateTime utc, float? cpu, float? carte, float? charge, Mode mode)
        {
            if (!cpu.HasValue || !charge.HasValue) return;
            long m = Historique.MinuteDe(utc);
            if (_minute >= 0 && m != _minute && _nombre > 0)
            {
                int bande = Bande(_sommeCharge / _nombre);
                _stable = bande >= 0 && bande == _bande ? _stable + 1 : 0;
                _bande = bande;

                // Trois minutes au même niveau : la température a eu le temps de se poser.
                if (_stable >= 3) Ajouter((int)(m / 1440), bande + 2 * (int)mode, _sommeEcart / _nombre);
                _sommeEcart = _sommeCharge = 0;
                _nombre = 0;
            }

            _minute = m;
            _sommeEcart += cpu.Value - (carte ?? 0);
            _sommeCharge += charge.Value;
            _nombre++;
        }

        private void Ajouter(int jour, int cle, double ecart)
        {
            JourMesure j = _jours.FirstOrDefault(x => x.Jour == jour && x.Cle == cle);
            if (j == null) _jours.Add(j = new JourMesure { Jour = jour, Cle = cle });
            j.N++;
            j.Somme += ecart;
            if (j.N % 10 == 0 || j.N == MinutesParJour) Enregistrer();
        }

        private void Enregistrer()
        {
            // Un an suffit largement, et le fichier reste minuscule.
            if (_jours.Count > 4000) _jours.RemoveRange(0, _jours.Count - 4000);
            if (_enregistrer != null) _enregistrer(_jours);
        }

        /// <summary>Après un nettoyage, on repart de zéro.</summary>
        public void Repartir()
        {
            _jours.Clear();
            Enregistrer();
        }

        public EtatPoussiere Evaluer()
        {
            var e = new EtatPoussiere();
            double poids = 0, somme = 0;
            int manque = 2 * JoursParPeriode;
            foreach (IGrouping<int, JourMesure> g in _jours.Where(j => j.N >= MinutesParJour).GroupBy(j => j.Cle))
            {
                List<double> v = g.OrderBy(j => j.Jour).Select(j => j.Somme / j.N).ToList();
                manque = Math.Min(manque, Math.Max(0, 2 * JoursParPeriode - v.Count));
                if (v.Count < 2 * JoursParPeriode) continue;
                List<double> avant = v.Take(JoursParPeriode).ToList(), apres = v.Skip(v.Count - JoursParPeriode).ToList();
                double erreur = Math.Sqrt((Variance(avant) + Variance(apres)) / JoursParPeriode + 0.05);
                double p = 1 / (erreur * erreur);
                poids += p;
                somme += p * (apres.Average() - avant.Average());
            }

            e.JoursManquants = manque;
            if (poids <= 0) return e;
            e.Ecart = (float)(somme / poids);
            if (Math.Sqrt(1 / poids) > 2)
            {
                e.TropVariable = true;
                return e;
            }

            e.Avis = e.Ecart >= 5 ? Poussiere.ANettoyer : e.Ecart >= 3 ? Poussiere.ASurveiller : Poussiere.Propre;
            return e;
        }

        private static double Variance(List<double> v)
        {
            double m = v.Average();
            return v.Sum(x => (x - m) * (x - m)) / (v.Count - 1);
        }
    }
}
