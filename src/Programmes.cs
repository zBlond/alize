using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Alize
{
    /// <summary>
    /// Liste des programmes ouverts, donnée d'un bloc par Windows. Aucun programme n'est ouvert ni lu :
    /// un anti-triche n'a donc rien à redire, même pendant un jeu.
    /// </summary>
    internal static class Programmes
    {
        internal struct Vue
        {
            public int Id;
            public string Nom;  // sans « .exe »
            public long Temps;  // temps de processeur utilisé depuis son ouverture, en dixièmes de microseconde
        }

        private static readonly object Verrou = new object();
        private static IntPtr _memoire;
        private static int _taille = 512 * 1024;

        public static List<Vue> Lister()
        {
            var l = new List<Vue>();
            if (!Systeme.Windows || IntPtr.Size != 8) return l;
            lock (Verrou)
            {
                for (int essai = 0; essai < 6; essai++)
                {
                    if (_memoire == IntPtr.Zero) _memoire = Marshal.AllocHGlobal(_taille);
                    int faut;
                    int r = NtQuerySystemInformation(5, _memoire, _taille, out faut);
                    if (r == unchecked((int)0xC0000004))
                    {
                        // Pas assez de place : on agrandit, avec de la marge pour les programmes qui s'ouvrent entre-temps.
                        Marshal.FreeHGlobal(_memoire);
                        _memoire = IntPtr.Zero;
                        _taille = Math.Min(64 * 1024 * 1024, Math.Max(_taille * 2, faut + 64 * 1024));
                        continue;
                    }

                    if (r != 0) return l;
                    IntPtr p = _memoire;
                    while (true)
                    {
                        int suite = Marshal.ReadInt32(p, 0), longueur = (ushort)Marshal.ReadInt16(p, 0x38);
                        IntPtr nom = Marshal.ReadIntPtr(p, 0x40);
                        string n = longueur > 0 && nom != IntPtr.Zero ? Marshal.PtrToStringUni(nom, longueur / 2) : "";
                        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                        l.Add(new Vue { Id = (int)Marshal.ReadInt64(p, 0x50), Nom = n, Temps = Marshal.ReadInt64(p, 0x28) + Marshal.ReadInt64(p, 0x30) });
                        if (suite <= 0) return l;
                        p = new IntPtr(p.ToInt64() + suite);
                    }
                }
            }

            return l;
        }

        /// <summary>Emplacement d'un programme, demandé à Windows sans ouvrir ce programme. Vide si Windows ne le dit pas.</summary>
        public static string Chemin(int id)
        {
            if (!Systeme.Windows || IntPtr.Size != 8) return "";
            const int place = 2048;
            IntPtr demande = Marshal.AllocHGlobal(24), texte = Marshal.AllocHGlobal(place);
            try
            {
                Marshal.WriteInt64(demande, 0, id);
                Marshal.WriteInt64(demande, 8, (long)place << 16); // longueur 0, puis place disponible
                Marshal.WriteIntPtr(demande, 16, texte);
                int faut;
                if (NtQuerySystemInformation(88, demande, 24, out faut) != 0) return "";
                return Marshal.PtrToStringUni(texte, (ushort)Marshal.ReadInt16(demande, 8) / 2);
            }
            finally
            {
                Marshal.FreeHGlobal(demande);
                Marshal.FreeHGlobal(texte);
            }
        }

        public static string Nom(int id)
        {
            foreach (Vue v in Lister()) if (v.Id == id) return v.Nom;
            return "";
        }

        private static readonly Dictionary<string, string> Connus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "System", "Windows" }, { "svchost", "Windows" }, { "dwm", "Windows" }, { "csrss", "Windows" }, { "services", "Windows" }, { "lsass", "Windows" },
            { "WmiPrvSE", "Windows" }, { "RuntimeBroker", "Windows" }, { "SearchIndexer", "Windows" }, { "SearchHost", "Windows" }, { "Registry", "Windows" },
            { "ShellExperienceHost", "Windows" }, { "StartMenuExperienceHost", "Windows" }, { "sihost", "Windows" }, { "audiodg", "Windows" }, { "fontdrvhost", "Windows" },
            { "TiWorker", "Windows Update" }, { "TrustedInstaller", "Windows Update" }, { "MoUsoCoreWorker", "Windows Update" }, { "MemCompression", "Windows" },
            { "MsMpEng", "Microsoft Defender" }, { "explorer", "Windows" }, { "Memory Compression", "Windows" },
            { "msedge", "Edge" }, { "msedgewebview2", "Edge" }, { "chrome", "Chrome" }, { "firefox", "Firefox" }, { "brave", "Brave" }, { "opera", "Opera" },
            { "steam", "Steam" }, { "steamwebhelper", "Steam" }, { "EpicGamesLauncher", "Epic Games" }, { "EpicWebHelper", "Epic Games" },
            { "wallpaper32", "Wallpaper Engine" }, { "wallpaper64", "Wallpaper Engine" }, { "webwallpaper32", "Wallpaper Engine" }, { "webwallpaper64", "Wallpaper Engine" },
            { "SevenDeadlySins_Origin", "Seven Deadly Sins" }, { "SevenDeadlySins", "Seven Deadly Sins" }, { "Client-Win64-Shipping", "Wuthering Waves" }, { "Wuthering Waves", "Wuthering Waves" },
            { "GenshinImpact", "Genshin Impact" }, { "StarRail", "Honkai Star Rail" }, { "ZenlessZoneZero", "Zenless Zone Zero" }, { "FortniteClient", "Fortnite" }, { "RocketLeague", "Rocket League" },
            { "cs2", "Counter-Strike 2" }, { "r5apex", "Apex Legends" }, { "r5apex_dx12", "Apex Legends" }, { "GTA5", "GTA V" }, { "GTA5_Enhanced", "GTA V" }, { "Minecraft.Windows", "Minecraft" },
            { "RobloxPlayerBeta", "Roblox" }, { "javaw", "Java" }, { "Code", "Visual Studio Code" }, { "obs64", "OBS" }, { "Alize", "Alizé" },
            { "NVIDIA Overlay", "NVIDIA" }, { "nvcontainer", "NVIDIA" }, { "NVDisplay.Container", "NVIDIA" }, { "NVIDIA App", "NVIDIA" }
        };

        /// <summary>« webwallpaper64 » devient « Wallpaper Engine », « VALORANT-Win64-Shipping » devient « VALORANT ».</summary>
        public static string NomLisible(string programme)
        {
            if (string.IsNullOrEmpty(programme)) return "Windows";
            string n;
            if (Connus.TryGetValue(programme, out n)) return n;
            foreach (string fin in new[] { "-Win64-Shipping", "-WinGDK-Shipping", "-Win64", "_x64", "64" })
                if (programme.Length > fin.Length + 2 && programme.EndsWith(fin, StringComparison.OrdinalIgnoreCase))
                {
                    programme = programme.Substring(0, programme.Length - fin.Length);
                    break;
                }

            if (Connus.TryGetValue(programme, out n)) return n;
            programme = char.ToUpper(programme[0]) + programme.Substring(1);
            return programme.Length > 18 ? Raccourcir(Separer(programme), 20) : programme;
        }

        /// <summary>« MonGrandJeu_Suite » devient « Mon Grand Jeu Suite ». Seulement pour les longs noms : « YouTube » doit rester « YouTube ».</summary>
        public static string Separer(string nom)
        {
            var s = new System.Text.StringBuilder();
            for (int i = 0; i < nom.Length; i++)
            {
                char c = nom[i];
                if (c == '_' || c == '-' || c == ' ')
                {
                    if (s.Length > 0 && s[s.Length - 1] != ' ') s.Append(' ');
                    continue;
                }

                bool coupe = i > 0 && char.IsUpper(c) && (char.IsLower(nom[i - 1]) || (char.IsUpper(nom[i - 1]) && i + 1 < nom.Length && char.IsLower(nom[i + 1])));
                if (coupe && s.Length > 0 && s[s.Length - 1] != ' ') s.Append(' ');
                s.Append(c);
            }

            return s.ToString().Trim();
        }

        /// <summary>Garde des mots entiers. Un seul mot trop long est coupé.</summary>
        public static string Raccourcir(string nom, int max)
        {
            if (nom.Length <= max) return nom;
            int fin = nom.LastIndexOf(' ', max);
            return fin >= 4 ? nom.Substring(0, fin) : nom.Substring(0, max - 3) + "…";
        }

        /// <summary>Nom d'un jeu d'après le titre de sa fenêtre, souvent écrit sans espaces.</summary>
        public static string TitreLisible(string titre)
        {
            string n;
            if (Connus.TryGetValue(titre, out n)) return n;
            return titre.Length > 12 && titre.IndexOf(' ') < 0 ? Separer(titre) : titre;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQuerySystemInformation(int quoi, IntPtr memoire, int taille, out int faut);
    }

    /// <summary>Part du processeur utilisée par un programme, en %.</summary>
    internal sealed class Gourmand
    {
        public string Nom;
        public float Part;
    }

    /// <summary>Qui fait travailler le processeur, donc qui le fait chauffer. Mesuré toutes les trois secondes, puis lissé.</summary>
    internal sealed class SuiviProgrammes
    {
        private readonly int _coeurs = Math.Max(1, Environment.ProcessorCount);
        private Dictionary<int, long> _avant;
        private DateTime _quand;
        private Dictionary<string, float> _parts = new Dictionary<string, float>();

        /// <summary>Pour la démonstration.</summary>
        public static List<Gourmand> Exemple;

        private List<Gourmand> _liste = new List<Gourmand>();
        public List<Gourmand> Liste { get { return Exemple ?? _liste; } }

        public void Tour(DateTime utc)
        {
            if (Exemple != null || (utc - _quand).TotalSeconds < 3) return;
            Tour(utc, Programmes.Lister());
        }

        internal void Tour(DateTime utc, List<Programmes.Vue> vues)
        {
            double secondes = (utc - _quand).TotalSeconds;
            var temps = new Dictionary<int, long>();
            var parts = new Dictionary<string, float>();
            foreach (Programmes.Vue v in vues)
            {
                if (v.Id == 0) continue; // le temps de repos, compté comme un programme
                temps[v.Id] = v.Temps;
                long avant;
                if (_avant == null || !_avant.TryGetValue(v.Id, out avant) || v.Temps < avant) continue;
                string nom = Programmes.NomLisible(v.Nom);
                float part = (float)((v.Temps - avant) / 1e7 / secondes / _coeurs * 100), deja;
                parts.TryGetValue(nom, out deja);
                parts[nom] = deja + part;
            }

            bool premiere = _avant == null || secondes > 15;
            _avant = temps;
            _quand = utc;
            if (premiere)
            {
                _parts.Clear();
                return;
            }

            var lisse = new Dictionary<string, float>();
            foreach (string nom in parts.Keys.Union(_parts.Keys))
            {
                float neuf, vieux;
                parts.TryGetValue(nom, out neuf);
                float v = _parts.TryGetValue(nom, out vieux) ? vieux * 0.5f + neuf * 0.5f : neuf;
                if (v >= 0.2f) lisse[nom] = v;
            }

            _parts = lisse;
            _liste = lisse.OrderByDescending(p => p.Value).Take(4).Select(p => new Gourmand { Nom = p.Key, Part = Math.Min(100, p.Value) }).ToList();
        }

        /// <summary>Ce qu'Alizé utilise lui-même depuis son ouverture, pour le diagnostic.</summary>
        public static string Soi()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                {
                    double depuis = Math.Max(1, (DateTime.Now - p.StartTime).TotalSeconds);
                    return (p.TotalProcessorTime.TotalSeconds / depuis / Environment.ProcessorCount * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                        + " % du processeur, " + p.WorkingSet64 / 1048576 + " Mo, ouvert depuis " + Math.Round(depuis / 60) + " min";
                }
            }
            catch (Exception e)
            {
                return "illisible (" + e.GetType().Name + ")";
            }
        }
    }
}
