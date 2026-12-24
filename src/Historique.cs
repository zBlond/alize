using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Alize
{
    /// <summary>Moyennes d'une minute : processeur, carte graphique, carte mère, stockage, ventilos.</summary>
    internal sealed class PointHistorique
    {
        public long Minute; // minutes depuis 1970
        public readonly float?[] Valeurs = new float?[Historique.Series];
    }

    /// <summary>
    /// Garde sept jours de températures dans un petit fichier texte, une ligne par minute.
    /// </summary>
    internal sealed class Historique
    {
        public const int Series = 5;
        public const int MinutesGardees = 7 * 24 * 60;
        private static readonly DateTime Origine = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly object _verrou = new object();
        private readonly List<PointHistorique> _points = new List<PointHistorique>();
        private readonly double[] _sommes = new double[Series];
        private readonly int[] _nombres = new int[Series];
        private readonly string _chemin;
        private long _minute = -1;

        public Historique(string chemin)
        {
            _chemin = chemin;
        }

        public static long MinuteDe(DateTime utc)
        {
            return (long)Math.Floor((utc - Origine).TotalMinutes);
        }

        public static DateTime HeureDe(long minute)
        {
            return Origine.AddMinutes(minute);
        }

        public void Charger(DateTime maintenant)
        {
            if (_chemin == null) return;
            try
            {
                if (!File.Exists(_chemin)) return;
                long limite = MinuteDe(maintenant) - MinutesGardees;
                long max = MinuteDe(maintenant) + 1;
                int lues = 0;
                lock (_verrou)
                {
                    _points.Clear();
                    foreach (string ligne in File.ReadLines(_chemin))
                    {
                        lues++;
                        PointHistorique p = Lire(ligne);
                        if (p == null || p.Minute < limite || p.Minute > max) continue;
                        if (_points.Count > 0 && p.Minute <= _points[_points.Count - 1].Minute) continue;
                        _points.Add(p);
                    }
                }

                // On allège le fichier quand il contient beaucoup de vieilles lignes.
                if (lues > _points.Count + 2000) Reecrire();
            }
            catch (Exception e)
            {
                Journal.Ecrire("Historique illisible", e);
            }
        }

        private static PointHistorique Lire(string ligne)
        {
            string[] c = ligne.Split(';');
            long m;
            if (c.Length < Series + 1 || !long.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out m)) return null;
            var p = new PointHistorique { Minute = m };
            for (int i = 0; i < Series; i++)
            {
                float v;
                if (float.TryParse(c[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > -50 && v < 150) p.Valeurs[i] = v;
            }

            return p;
        }

        private static string Ecrire(PointHistorique p)
        {
            var s = new StringBuilder(p.Minute.ToString(CultureInfo.InvariantCulture));
            foreach (float? v in p.Valeurs) s.Append(';').Append(v.HasValue ? v.Value.ToString("0.0", CultureInfo.InvariantCulture) : "");
            return s.ToString();
        }

        private void Reecrire()
        {
            string provisoire = _chemin + ".nouveau";
            lock (_verrou) File.WriteAllLines(provisoire, _points.Select(Ecrire).ToArray());
            File.Delete(_chemin);
            File.Move(provisoire, _chemin);
        }

        /// <summary>Ajoute une mesure. Une ligne est écrite à chaque changement de minute.</summary>
        public void Noter(DateTime maintenant, params float?[] valeurs)
        {
            long m = MinuteDe(maintenant);
            if (_minute < 0) _minute = m;
            if (m != _minute)
            {
                Clore();
                _minute = m;
            }

            for (int i = 0; i < Series && i < valeurs.Length; i++)
            {
                if (!valeurs[i].HasValue) continue;
                _sommes[i] += valeurs[i].Value;
                _nombres[i]++;
            }
        }

        public void Clore()
        {
            if (_minute < 0 || _nombres.All(n => n == 0)) return;
            var p = new PointHistorique { Minute = _minute };
            for (int i = 0; i < Series; i++)
            {
                if (_nombres[i] > 0) p.Valeurs[i] = (float)(_sommes[i] / _nombres[i]);
                _sommes[i] = 0;
                _nombres[i] = 0;
            }

            lock (_verrou)
            {
                if (_points.Count > 0 && _points[_points.Count - 1].Minute >= p.Minute) return;
                _points.Add(p);
                while (_points.Count > 0 && _points[0].Minute < p.Minute - MinutesGardees) _points.RemoveAt(0);
            }

            if (_chemin == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_chemin));
                File.AppendAllText(_chemin, Ecrire(p) + "\n");
            }
            catch (Exception e)
            {
                Journal.Ecrire("Historique non écrit", e);
            }
        }

        public int NombrePoints
        {
            get { lock (_verrou) return _points.Count; }
        }

        /// <summary>
        /// Résume une période en un nombre fixe de colonnes. Une colonne sans mesure (PC éteint) reste vide.
        /// </summary>
        public float?[][] Resumer(DateTime fin, int minutes, int colonnes)
        {
            var sommes = new double[Series, colonnes];
            var nombres = new int[Series, colonnes];
            long depart = MinuteDe(fin) - minutes;
            lock (_verrou)
            {
                for (int k = _points.Count - 1; k >= 0; k--)
                {
                    PointHistorique p = _points[k];
                    if (p.Minute <= depart) break;
                    int c = (int)((p.Minute - depart - 1) * colonnes / minutes);
                    if (c < 0 || c >= colonnes) continue;
                    for (int i = 0; i < Series; i++)
                    {
                        if (!p.Valeurs[i].HasValue) continue;
                        sommes[i, c] += p.Valeurs[i].Value;
                        nombres[i, c]++;
                    }
                }
            }

            var r = new float?[Series][];
            for (int i = 0; i < Series; i++)
            {
                r[i] = new float?[colonnes];
                for (int c = 0; c < colonnes; c++)
                    if (nombres[i, c] > 0) r[i][c] = (float)(sommes[i, c] / nombres[i, c]);
            }

            return r;
        }
    }
}
