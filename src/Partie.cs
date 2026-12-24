using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;

namespace Alize
{
    /// <summary>Résumé d'une partie : combien de temps, et à quel point ça a chauffé.</summary>
    [DataContract]
    internal sealed class Bilan
    {
        [DataMember] public string Nom = "";
        [DataMember] public long Fin;            // minutes depuis 1970
        [DataMember] public double Minutes;
        [DataMember] public float CpuMax, CpuMoyen, GpuMax, GpuMoyen;
        [DataMember] public double MinutesChaudes; // processeur ou carte graphique à 80° ou plus
        [DataMember] public float VentilosMoyen;
        [DataMember] public float Seuil; // température comptée comme chaude, 0 dans les anciens bilans

        public float SeuilChaud { get { return Seuil > 0 ? Seuil : 80; } }
    }

    /// <summary>Ce qui occupe l'écran. Remplacé par une version simulée dans les essais.</summary>
    internal interface IEcran
    {
        /// <summary>
        /// Nom du programme qui prend tout l'écran, ou null. « lecteur » est vrai pour un navigateur ou un lecteur vidéo :
        /// il montre sûrement un film, pas un jeu.
        /// </summary>
        string PleinEcran(out bool lecteur);

        /// <summary>Nom du programme de ce dernier plein écran, vide si Windows ne le donne pas.</summary>
        string Programme { get; }
    }

    /// <summary>
    /// Repère le début et la fin d'une partie : un programme en plein écran qui fait travailler la carte graphique.
    /// Un petit jeu limité à 60 images par seconde la charge à peine, d'où un seuil bas. Un navigateur ou un lecteur
    /// vidéo doit la faire travailler bien plus pour compter comme un jeu.
    /// </summary>
    internal sealed class SuiviPartie
    {
        public const float ChargeMini = 10f, ChargeMiniLecteur = 45f;
        private const float AttenteDebut = 20f, AttenteFin = 90f;
        private const double DureeMini = 5;
        public float Chaud = 80f; // 90 sur un portable

        private float _pourDebut, _pourFin;
        private double _secondes, _chaudes, _sommeCpu, _sommeGpu, _sommeVentilos;
        private double _tCpu, _tGpu, _tVentilos;
        private float _cpuMax, _gpuMax;
        private float _charge;

        public bool EnJeu { get; private set; }
        public string Nom { get; private set; }

        public SuiviPartie()
        {
            Nom = "";
        }

        /// <summary>Renvoie le bilan quand une partie vient de se terminer, sinon null.</summary>
        public Bilan Tour(DateTime utc, string pleinEcran, bool lecteur, float? chargeGpu, float? cpu, float? gpu, float? ventilos, float dt)
        {
            // Charge inconnue : on fait confiance au plein écran, sauf pour un lecteur vidéo.
            _charge += ((chargeGpu ?? (lecteur ? 0 : 100)) - _charge) * (1 - (float)Math.Exp(-dt / 6));

            if (!EnJeu)
            {
                bool joue = pleinEcran != null && _charge >= (lecteur ? ChargeMiniLecteur : ChargeMini);
                _pourDebut = joue ? _pourDebut + dt : 0;
                if (_pourDebut < AttenteDebut) return null;
                EnJeu = true;
                Nom = pleinEcran;
                _secondes = _pourDebut;
                _chaudes = _sommeCpu = _sommeGpu = _sommeVentilos = _tCpu = _tGpu = _tVentilos = 0;
                _cpuMax = _gpuMax = 0;
                _pourFin = 0;
            }

            // Un écran de chargement ou un retour rapide au bureau ne termine pas la partie.
            bool toujours = pleinEcran != null && pleinEcran == Nom;
            _pourFin = toujours ? 0 : _pourFin + dt;
            _secondes += dt;
            if (toujours)
            {
                if (cpu.HasValue) { _sommeCpu += cpu.Value * dt; _tCpu += dt; _cpuMax = Math.Max(_cpuMax, cpu.Value); }
                if (gpu.HasValue) { _sommeGpu += gpu.Value * dt; _tGpu += dt; _gpuMax = Math.Max(_gpuMax, gpu.Value); }
                if (ventilos.HasValue) { _sommeVentilos += ventilos.Value * dt; _tVentilos += dt; }
                if (cpu >= Chaud || gpu >= Chaud) _chaudes += dt;
            }

            return _pourFin >= AttenteFin ? Terminer(utc) : null;
        }

        public Bilan Terminer(DateTime utc)
        {
            if (!EnJeu) return null;
            EnJeu = false;
            _pourDebut = 0;
            double minutes = (_secondes - _pourFin) / 60;
            string nom = Nom;
            Nom = "";
            if (minutes < DureeMini) return null;
            return new Bilan
            {
                Nom = nom,
                Fin = Historique.MinuteDe(utc.AddSeconds(-_pourFin)),
                Minutes = minutes,
                CpuMax = _cpuMax,
                GpuMax = _gpuMax,
                CpuMoyen = _tCpu > 0 ? (float)(_sommeCpu / _tCpu) : 0,
                GpuMoyen = _tGpu > 0 ? (float)(_sommeGpu / _tGpu) : 0,
                VentilosMoyen = _tVentilos > 0 ? (float)(_sommeVentilos / _tVentilos) : 0,
                MinutesChaudes = _chaudes / 60,
                Seuil = Chaud
            };
        }
    }

    /// <summary>Choisit le mode appliqué : le jeu passe avant la nuit, qui passe avant le choix de l'utilisateur.</summary>
    internal static class Automatisme
    {
        public static bool EstNuit(int heure, int debut, int fin)
        {
            if (debut == fin) return false;
            return debut < fin ? heure >= debut && heure < fin : heure >= debut || heure < fin;
        }

        /// <summary>Le mode Frais est-il voulu maintenant ? Le jeu en cours passe avant le choix général.</summary>
        public static bool Frais(Reglages r, bool enJeu, string jeu, out bool parJeu)
        {
            ReglageJeu j = enJeu ? r.Jeu(jeu) : null;
            parJeu = r.Portable && j != null && j.Frais >= 0;
            return r.Portable && (parJeu ? j.Frais == 1 : r.Frais);
        }

        public static Mode Choisir(Reglages r, bool enJeu, DateTime heureLocale, out Raison raison, string jeu = null)
        {
            if (r.Portable)
            {
                raison = Raison.Choisi;
                return Mode.Bios;
            }

            ReglageJeu j = enJeu ? r.Jeu(jeu) : null;
            if (j != null && j.Mode > 0)
            {
                raison = Raison.CeJeu;
                return (Mode)j.Mode;
            }

            if (r.ModeJeu && enJeu)
            {
                raison = Raison.Jeu;
                return (Mode)r.ModeEnJeu;
            }

            if (r.ModeNuit && EstNuit(heureLocale.Hour, r.NuitDebut, r.NuitFin))
            {
                raison = Raison.Nuit;
                return Mode.Silencieux;
            }

            raison = Raison.Choisi;
            return (Mode)r.Mode;
        }
    }

    /// <summary>Regarde quelle fenêtre est devant, et si elle couvre tout son écran.</summary>
    internal sealed class EcranWindows : IEcran
    {
        private static readonly HashSet<string> Lecteurs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "msedgewebview2", "firefox", "opera", "brave", "vivaldi", "iexplore", "WWAHost", "ApplicationFrameHost",
            "vlc", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64", "mpv", "PotPlayer", "PotPlayer64", "PotPlayerMini", "PotPlayerMini64",
            "wmplayer", "Microsoft.Media.Player", "Video.UI", "kodi", "Plex", "Plex HTPC", "stremio", "spotify", "obs64", "POWERPNT"
        };

        private sealed class Vue
        {
            public string Nom, Programme;
            public bool Lecteur;
        }

        // Le nom est retenu par fenêtre : certains jeux changent de titre en cours de partie.
        private readonly Dictionary<IntPtr, Vue> _vues = new Dictionary<IntPtr, Vue>();

        public string Programme { get; private set; }

        public string PleinEcran(out bool lecteur)
        {
            lecteur = false;
            Programme = "";
            if (!Systeme.Windows) return null;
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero || h == GetShellWindow() || h == GetDesktopWindow()) return null;

                Rect f;
                if (!GetWindowRect(h, out f)) return null;
                var info = new InfosEcran { Taille = Marshal.SizeOf(typeof(InfosEcran)) };
                if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref info)) return null;
                Rect e = info.Ecran;
                if (f.Gauche > e.Gauche || f.Haut > e.Haut || f.Droite < e.Droite || f.Bas < e.Bas) return null;

                // Barre des tâches masquée : une fenêtre ordinaire agrandie couvre aussi l'écran, mais elle garde sa barre de titre.
                if (IsZoomed(h) && (GetWindowLong(h, -16) & 0xC00000) == 0xC00000) return null;

                var classe = new StringBuilder(64);
                GetClassName(h, classe, classe.Capacity);
                string c = classe.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return null;

                Vue v;
                if (!_vues.TryGetValue(h, out v))
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == 0 || pid == Process.GetCurrentProcess().Id) return null;
                    if (_vues.Count > 100) _vues.Clear();
                    _vues[h] = v = Decrire((int)pid, h);
                }

                lecteur = v.Lecteur;
                Programme = v.Programme;
                return v.Nom;
            }
            catch (Exception ex)
            {
                Journal.Ecrire("Lecture de la fenêtre active", ex);
                return null;
            }
        }

        private static Vue Decrire(int pid, IntPtr h)
        {
            string programme = Programmes.Nom(pid); // sans jamais ouvrir le jeu : son anti-triche pourrait le prendre mal
            var titre = new StringBuilder(120);
            GetWindowText(h, titre, titre.Capacity);
            string t = titre.ToString().Trim();
            return new Vue
            {
                Nom = t.Length > 0 && t.Length <= 40 ? Programmes.TitreLisible(t) : programme.Length > 0 ? Programmes.NomLisible(programme) : Langue.T("Un jeu"),
                Programme = programme,
                Lecteur = Lecteurs.Contains(programme)
            };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Gauche, Haut, Droite, Bas; }

        [StructLayout(LayoutKind.Sequential)]
        private struct InfosEcran { public int Taille; public Rect Ecran; public Rect Travail; public uint Options; }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr h, uint options);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr m, ref InfosEcran i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int indice);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }

    /// <summary>Les jeux déjà lancés, pour pouvoir leur choisir un mode.</summary>
    internal static class JeuxVus
    {
        public static List<JeuVu> Lire()
        {
            return (Fichiers.LireJson<List<JeuVu>>(Dossiers.Jeux) ?? new List<JeuVu>()).Where(j => j != null && !string.IsNullOrEmpty(j.Cle) && !string.IsNullOrEmpty(j.Nom)).ToList();
        }

        /// <summary>Renvoie la liste à jour, le plus récent d'abord. L'ancienne liste n'est pas modifiée : l'interface la lit peut-être.</summary>
        public static List<JeuVu> Noter(List<JeuVu> liste, string cle, string nom, DateTime utc)
        {
            List<JeuVu> l = liste.Where(j => j.Cle != cle).Take(39).ToList();
            l.Insert(0, new JeuVu { Cle = cle, Nom = nom, Vu = Historique.MinuteDe(utc) });
            Fichiers.EcrireJson(Dossiers.Jeux, l);
            return l;
        }
    }

    /// <summary>Les dernières parties, gardées d'une fois sur l'autre.</summary>
    internal static class Parties
    {
        public static List<Bilan> Lire()
        {
            List<Bilan> l = Fichiers.LireJson<List<Bilan>>(Dossiers.Parties) ?? new List<Bilan>();
            return l.Where(b => b != null && b.Minutes > 0 && b.Nom != null).ToList();
        }

        public static void Ajouter(List<Bilan> liste, Bilan b)
        {
            liste.Add(b);
            while (liste.Count > 30) liste.RemoveAt(0);
            Fichiers.EcrireJson(Dossiers.Parties, liste);
        }
    }
}
