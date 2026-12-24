using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Alize
{
    internal static class Systeme
    {
        public static readonly bool Windows = Environment.OSVersion.Platform == PlatformID.Win32NT;

        /// <summary>Vrai si le PC a une batterie : c'est sûrement un portable.</summary>
        public static bool Batterie
        {
            get
            {
                if (!Windows) return false;
                try
                {
                    System.Windows.Forms.BatteryChargeStatus b = System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus;
                    return b != System.Windows.Forms.BatteryChargeStatus.Unknown && (b & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0;
                }
                catch
                {
                    return false;
                }
            }
        }

        public static string CheminExe
        {
            get { return Assembly.GetExecutingAssembly().Location; }
        }

        public static DateTime HeureDemarrage()
        {
            long ms = Windows ? (long)GetTickCount64() : Environment.TickCount;
            return DateTime.UtcNow.AddMilliseconds(-ms);
        }

        /// <summary>Numéro de version de Windows : 22621 pour Windows 11 22H2. Zéro s'il est illisible.</summary>
        public static int Build
        {
            get
            {
                if (!Windows) return 0;
                try
                {
                    int build;
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                        return int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out build) ? build : 0;
                }
                catch
                {
                    return 0;
                }
            }
        }

        public static string VersionWindows()
        {
            if (!Windows) return "simulation";
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build;
                    int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out build);
                    return "Windows " + (build >= 22000 ? "11" : "10") + " " + k.GetValue("DisplayVersion") + " (" + build + ")";
                }
            }
            catch
            {
                return Environment.OSVersion.VersionString;
            }
        }

        public static void Ouvrir(string cible)
        {
            try { Process.Start(new ProcessStartInfo(cible) { UseShellExecute = true }); }
            catch (Exception e) { Journal.Ecrire("Ouverture impossible : " + cible, e); }
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();
    }

    /// <summary>Repère les logiciels qui règlent déjà les ventilos : à deux dessus, ils se gênent.</summary>
    internal static class Conflits
    {
        private static readonly Dictionary<string, string> Noms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Souffle", "Souffle" }, // l'ancien nom de cette appli
            { "SIV", "le SIV de Gigabyte" },
            { "thermald", "le SIV de Gigabyte" },
            { "EasyTuneEngineService", "EasyTune de Gigabyte" },
            { "EasyTuneEngine", "EasyTune de Gigabyte" },
            { "EasyTune", "EasyTune de Gigabyte" },
            { "FanControl", "FanControl" },
            { "FanControl.Service", "FanControl" },
            { "SpeedFan", "SpeedFan" },
            { "ArgusMonitor", "Argus Monitor" },
            { "Argus Monitor", "Argus Monitor" }
        };

        private static readonly KeyValuePair<string, string>[] DossiersConnus =
        {
            new KeyValuePair<string, string>(@"\gigabyte\siv", "le SIV de Gigabyte"),
            new KeyValuePair<string, string>(@"\gigabyte\easytune", "EasyTune de Gigabyte")
        };

        // Un programme déjà regardé ne change pas d'emplacement.
        private static Dictionary<int, string> _chemins = new Dictionary<int, string>();

        /// <summary>Reconnus à leur nom ou à leur dossier, sans jamais ouvrir un programme.</summary>
        public static string Chercher()
        {
            string trouve = null;
            var chemins = new Dictionary<int, string>();
            foreach (Programmes.Vue v in Programmes.Lister())
            {
                if (v.Id <= 4) continue;
                string nom, chemin;
                if (trouve == null && Noms.TryGetValue(v.Nom, out nom)) trouve = nom;
                if (!_chemins.TryGetValue(v.Id, out chemin) || !chemin.EndsWith("\\" + v.Nom.ToLowerInvariant() + ".exe", StringComparison.Ordinal)) chemin = Programmes.Chemin(v.Id).ToLowerInvariant();
                chemins[v.Id] = chemin;
                if (trouve != null) continue;
                foreach (KeyValuePair<string, string> d in DossiersConnus)
                    if (chemin.Contains(d.Key)) trouve = d.Value;
            }

            _chemins = chemins;
            return trouve;
        }
    }

    /// <summary>Installe, démarre avec Windows et désinstalle Alizé, sans programme d'installation séparé.</summary>
    internal static class Installation
    {
        public const string Affiche = "Alizé"; // ce que Windows montre
        private const string Nom = "Alize";    // sans accent dans les noms de fichiers et de tâches
        private const string CleDesinstallation = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Alize";
        private const string ClePilote = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";

        // Program Files : seul un administrateur peut y écrire. C'est important, car Alizé tourne avec ces droits.
        public static string Dossier
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Nom); }
        }

        public static string Exe
        {
            get { return Path.Combine(Dossier, Nom + ".exe"); }
        }

        /// <summary>Version d'avant, gardée à chaque mise à jour pour pouvoir y revenir.</summary>
        private static string Precedente
        {
            get { return Path.Combine(Dossier, Nom + "-precedente.exe"); }
        }

        /// <summary>Nom provisoire de la version qu'on quitte, le temps que Windows la libère.</summary>
        private static string Quittee
        {
            get { return Path.Combine(Dossier, Nom + "-quittee.exe"); }
        }

        private static string Raccourci
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Affiche + ".lnk"); }
        }

        public static bool LanceeDepuisInstallation
        {
            get { return string.Equals(Path.GetFullPath(Systeme.CheminExe), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase); }
        }

        // --- pilote des capteurs ----------------------------------------------

        public static string VersionPilote()
        {
            if (!Systeme.Windows) return null;
            try
            {
                using (RegistryKey racine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = racine.OpenSubKey(ClePilote))
                    return k == null ? null : k.GetValue("DisplayVersion") as string;
            }
            catch
            {
                return null;
            }
        }

        public static bool PiloteAbsent
        {
            get { return Systeme.Windows && string.IsNullOrEmpty(VersionPilote()); }
        }

        /// <summary>L'anti-triche de FACEIT refuse PawnIO : il faut le dire avant d'installer, pas après.</summary>
        public static bool FaceitInstalle
        {
            get
            {
                if (!Systeme.Windows) return false;
                try
                {
                    if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FACEIT AC"))) return true;
                    using (RegistryKey services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                        return services != null && services.GetSubKeyNames().Any(n => n.StartsWith("FACEIT", StringComparison.OrdinalIgnoreCase));
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Recherche de FACEIT", e);
                    return false;
                }
            }
        }

        /// <summary>Lance l'installateur officiel et signé de PawnIO, fourni tel quel dans Alizé.</summary>
        public static bool InstallerPilote()
        {
            if (!PiloteAbsent) return true;
            string chemin = Path.Combine(Dossier, "PawnIO_setup.exe");
            try
            {
                Directory.CreateDirectory(Dossier);
                Extraire("PawnIO_setup.exe", chemin);
                using (Process p = Process.Start(new ProcessStartInfo(chemin, "-install -silent") { UseShellExecute = false, CreateNoWindow = true }))
                {
                    if (!p.WaitForExit(90000))
                    {
                        Journal.Ecrire("L'installation de PawnIO dure trop longtemps");
                        return false;
                    }

                    if (p.ExitCode != 0) Journal.Ecrire("Installation de PawnIO : code " + p.ExitCode);
                }
            }
            catch (Exception e)
            {
                Journal.Ecrire("Installation de PawnIO impossible", e);
            }
            finally
            {
                try { if (File.Exists(chemin)) File.Delete(chemin); }
                catch (Exception e) { Journal.Ecrire("Installateur PawnIO non supprimé", e); }
            }

            return !PiloteAbsent;
        }

        /// <summary>Supprime ce qu'une installation interrompue aurait laissé.</summary>
        public static void Nettoyer()
        {
            foreach (string reste in new[] { "PawnIO_setup.exe", "demarrage.xml", Path.GetFileName(Quittee) })
            {
                try { File.Delete(Path.Combine(Dossier, reste)); }
                catch (Exception e) { Journal.Ecrire("Reste non supprimé : " + reste, e); }
            }
        }

        private static void Extraire(string ressource, string chemin)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ressource))
            using (FileStream f = File.Create(chemin))
                s.CopyTo(f);
        }

        // --- installation de l'appli --------------------------------------------

        public static void Installer(bool avecWindows)
        {
            ArreterAutresInstances();
            AncienNom.Retirer(!File.Exists(Exe));
            Directory.CreateDirectory(Dossier);
            GarderPrecedente();
            if (!LanceeDepuisInstallation) File.WriteAllBytes(Exe, File.ReadAllBytes(Systeme.CheminExe));
            Extraire("LICENCES.txt", Path.Combine(Dossier, "LICENCES.txt"));
            CreerRaccourci();
            InscrireDesinstallation(Programme.Version);
            DemarrerAvecWindows = avecWindows;
        }

        // --- retour à la version d'avant -------------------------------------------

        /// <summary>« 0.1 » pour un exe d'Alizé, null si le fichier n'existe pas.</summary>
        public static string VersionDe(string exe)
        {
            try
            {
                if (!File.Exists(exe)) return null;
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                return v.ProductName == Affiche ? v.FileMajorPart + "." + v.FileMinorPart + (v.FileBuildPart > 0 ? "." + v.FileBuildPart : "") : null;
            }
            catch (Exception e)
            {
                Journal.Ecrire("Version illisible : " + Path.GetFileName(exe), e);
                return null;
            }
        }

        /// <summary>Vrai si le fichier qu'on vient de lancer est exactement celui qui est installé.</summary>
        public static bool DejaInstallee()
        {
            if (VersionDe(Exe) != Programme.Version) return false;
            return Identiques(Systeme.CheminExe, Exe);
        }

        internal static bool Identiques(string a, string b)
        {
            try
            {
                if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
                return File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
            }
            catch (Exception e)
            {
                Journal.Ecrire("Comparaison avec la version installée", e);
                return false;
            }
        }

        public static string VersionPrecedente()
        {
            return VersionDe(Precedente);
        }

        private static void GarderPrecedente()
        {
            if (LanceeDepuisInstallation) return;
            string v = VersionDe(Exe);
            if (v == null || v == Programme.Version) return; // réinstallation : on garde celle qu'on avait déjà
            try { File.Copy(Exe, Precedente, true); }
            catch (Exception e) { Journal.Ecrire("Ancienne version non gardée", e); }
        }

        /// <summary>
        /// Remet l'ancienne version à la place de celle-ci. Windows laisse renommer un programme ouvert,
        /// mais pas l'effacer : il est supprimé juste après sa fermeture.
        /// </summary>
        public static bool RemettrePrecedente()
        {
            string version = VersionPrecedente();
            if (version == null) return false;
            try
            {
                if (File.Exists(Quittee)) File.Delete(Quittee);
                File.Move(Exe, Quittee);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Retour en arrière impossible", e);
                return false;
            }

            try
            {
                File.Move(Precedente, Exe);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Retour en arrière impossible, la version actuelle est remise", e);
                File.Move(Quittee, Exe);
                return false;
            }

            try { InscrireDesinstallation(version); }
            catch (Exception e) { Journal.Ecrire("Version affichée par Windows non corrigée", e); }
            EffacerPlusTard(null, Quittee);
            MoveFileEx(Quittee, null, 4); // et si elle résiste, Windows l'efface au prochain démarrage
            return true;
        }

        /// <summary>
        /// Un programme ouvert ne peut pas être effacé : une commande de Windows s'en charge juste après sa fermeture.
        /// </summary>
        private static void EffacerPlusTard(string dossierVide, params string[] fichiers)
        {
            string effacer = "del /q " + string.Join(" ", fichiers.Select(f => "\"" + f + "\"").ToArray());
            string commande = "/c ping -n 4 127.0.0.1 >nul & " + effacer + " & ping -n 6 127.0.0.1 >nul & " + effacer;
            if (dossierVide != null) commande += " & rmdir \"" + dossierVide + "\"";
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), commande)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory
            });
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string fichier, string vers, uint options);

        private static void ArreterAutresInstances()
        {
            int moi = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcessesByName(Nom))
            {
                using (p)
                {
                    try
                    {
                        if (p.Id == moi || !string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) continue;
                        Programme.DemanderFermeture();
                        if (!p.WaitForExit(9000)) Journal.Ecrire("L'ancienne version d'Alizé ne se ferme pas");
                    }
                    catch (Exception e)
                    {
                        Journal.Ecrire("Ancienne version", e);
                    }
                }
            }
        }

        private static void CreerRaccourci()
        {
            try
            {
                var lien = (IShellLinkW)new ShellLink();
                lien.SetPath(Exe);
                lien.SetWorkingDirectory(Dossier);
                lien.SetDescription("Températures et ventilos du PC");
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)lien).Save(Raccourci, true);
                Marshal.FinalReleaseComObject(lien);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Raccourci non créé", e);
            }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        // L'ordre des méthodes est celui de Windows : il ne faut pas le changer.
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder fichier, int taille, IntPtr infos, uint options);
            void GetIDList(out IntPtr liste);
            void SetIDList(IntPtr liste);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder nom, int taille);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string nom);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dossier, int taille);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dossier);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int taille);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
            void GetHotkey(out short touche);
            void SetHotkey(short touche);
            void GetShowCmd(out int affichage);
            void SetShowCmd(int affichage);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder icone, int taille, out int numero);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string icone, int numero);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string chemin, uint reserve);
            void Resolve(IntPtr fenetre, uint options);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string fichier);
        }

        private static void InscrireDesinstallation(string version)
        {
            using (RegistryKey racine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = racine.CreateSubKey(CleDesinstallation))
            {
                k.SetValue("DisplayName", Affiche);
                k.SetValue("DisplayVersion", version);
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("InstallLocation", Dossier);
                k.SetValue("UninstallString", "\"" + Exe + "\" --desinstaller");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
            }
        }

        // --- démarrage avec Windows ----------------------------------------------

        /// <summary>
        /// Une tâche planifiée plutôt que le dossier Démarrage : elle évite la demande d'autorisation à chaque connexion.
        /// </summary>
        public static bool DemarrerAvecWindows
        {
            get { return Systeme.Windows && Commande("schtasks.exe", "/Query /TN \"" + Nom + "\"") == 0; }
            set
            {
                if (!Systeme.Windows) return;
                if (!value)
                {
                    Commande("schtasks.exe", "/Delete /TN \"" + Nom + "\" /F");
                    return;
                }

                string xml = Path.Combine(Dossier, "demarrage.xml");
                try
                {
                    File.WriteAllText(xml, Tache(WindowsIdentity.GetCurrent().User.Value), Encoding.Unicode);
                    int code = Commande("schtasks.exe", "/Create /TN \"" + Nom + "\" /XML \"" + xml + "\" /F");
                    if (code != 0) Journal.Ecrire("Démarrage avec Windows refusé, code " + code);
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Démarrage avec Windows", e);
                }
                finally
                {
                    try { File.Delete(xml); }
                    catch (Exception e) { Journal.Ecrire("Fichier de tâche non supprimé", e); }
                }
            }
        }

        internal static string Tache(string sid)
        {
            // ExecutionTimeLimit à zéro : sinon Windows arrête la tâche au bout de trois jours.
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                   "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                   "  <RegistrationInfo><Description>Lance Alizé à l'ouverture de session.</Description></RegistrationInfo>\r\n" +
                   "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + sid + "</UserId><Delay>PT5S</Delay></LogonTrigger></Triggers>\r\n" +
                   "  <Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                   "  <Settings>\r\n" +
                   "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                   "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                   "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                   "    <AllowHardTerminate>false</AllowHardTerminate>\r\n" +
                   "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                   "    <Priority>5</Priority>\r\n" +
                   "  </Settings>\r\n" +
                   "  <Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(Exe) + "</Command><Arguments>--reduit</Arguments></Exec></Actions>\r\n" +
                   "</Task>\r\n";
        }

        internal static int Commande(string programme, string arguments)
        {
            try
            {
                string chemin = Path.Combine(Environment.SystemDirectory, programme);
                using (Process p = Process.Start(new ProcessStartInfo(chemin, arguments) { UseShellExecute = false, CreateNoWindow = true }))
                {
                    if (!p.WaitForExit(15000)) return -1;
                    return p.ExitCode;
                }
            }
            catch (Exception e)
            {
                Journal.Ecrire("Commande " + programme, e);
                return -1;
            }
        }

        // --- désinstallation -------------------------------------------------------

        public static void Desinstaller()
        {
            DemarrerAvecWindows = false;
            Programme.DemanderFermeture();
            Thread.Sleep(2500);
            new ModeFrais(new PuissanceWindows(), Dossiers.Frais).Rendre(); // si Alizé avait été coupé brutalement
            MiseAJour.Nettoyer();

            try { if (File.Exists(Raccourci)) File.Delete(Raccourci); }
            catch (Exception e) { Journal.Ecrire("Raccourci non supprimé", e); }

            try
            {
                using (RegistryKey racine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    racine.DeleteSubKeyTree(CleDesinstallation, false);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Entrée de désinstallation", e);
            }

            try { if (Directory.Exists(Dossiers.Donnees)) Directory.Delete(Dossiers.Donnees, true); }
            catch { /* rien de grave : ce sont seulement des réglages */ }

            EffacerPlusTard(Dossier, Exe, Precedente, Quittee, Path.Combine(Dossier, "LICENCES.txt"));
        }
    }

    /// <summary>
    /// Jusqu'à la version 0.3, l'appli s'appelait Souffle. En installant Alizé, on reprend ses réglages et ses mesures,
    /// puis on retire l'ancienne : à deux, elles se disputeraient les ventilos.
    /// </summary>
    internal static class AncienNom
    {
        public const string Nom = "Souffle";
        private static readonly string[] Mesures = { "reglages.json", "historique.csv", "parties.json", "poussiere.json" };

        private static string Dossier
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Nom); }
        }

        public static bool Installe
        {
            get { return Systeme.Windows && File.Exists(Path.Combine(Dossier, Nom + ".exe")); }
        }

        internal static string Donnees = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Nom);

        /// <summary>Copie les réglages et les mesures. Ce qui existe déjà sous le nouveau nom n'est remplacé que si on le demande.</summary>
        public static void Reprendre(bool remplacer)
        {
            foreach (string f in Mesures)
            {
                try
                {
                    string avant = Path.Combine(Donnees, f), apres = Path.Combine(Dossiers.Donnees, f);
                    if (!File.Exists(avant) || (File.Exists(apres) && !remplacer)) continue;
                    Directory.CreateDirectory(Dossiers.Donnees);
                    File.Copy(avant, apres, true);
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Reprise de " + f, e);
                }
            }
        }

        /// <summary>Ferme l'ancienne appli, reprend ce qu'elle a mesuré, puis l'enlève du PC.</summary>
        public static void Retirer(bool premiereFois)
        {
            string exe = Path.Combine(Dossier, Nom + ".exe");
            bool installee = File.Exists(exe);
            if (installee && !Fermer(exe))
            {
                Journal.Ecrire("Souffle ne se ferme pas : il reste installé");
                return;
            }

            Reprendre(premiereFois);
            if (installee)
            {
                Installation.Commande("schtasks.exe", "/Delete /TN \"" + Nom + "\" /F");
                foreach (string f in new[] { Nom + ".exe", Nom + "-precedente.exe", Nom + "-quittee.exe", "LICENCES.txt" })
                    Effacer(Path.Combine(Dossier, f));
                Effacer(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Nom + ".lnk"));
                Vider(Dossier);
                try
                {
                    using (RegistryKey racine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                        racine.DeleteSubKeyTree(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + Nom, false);
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Entrée de l'ancien nom", e);
                }
            }

            if (!Directory.Exists(Donnees)) return;
            foreach (string f in Mesures)
                if (File.Exists(Path.Combine(Dossiers.Donnees, f))) Effacer(Path.Combine(Donnees, f));
            Effacer(Path.Combine(Donnees, "session.txt"));
            Effacer(Path.Combine(Donnees, "journal.txt"));
            Vider(Donnees);
        }

        private static bool Fermer(string exe)
        {
            EventWaitHandle signal;
            if (EventWaitHandle.TryOpenExisting(@"Local\" + Nom + ".Fermer", out signal))
                using (signal) signal.Set();

            bool ferme = true;
            foreach (Process p in Process.GetProcessesByName(Nom))
                using (p)
                {
                    try
                    {
                        if (string.Equals(p.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase) && !p.WaitForExit(9000)) ferme = false;
                    }
                    catch (Exception e)
                    {
                        Journal.Ecrire("Fermeture de l'ancien nom", e); // sans doute déjà fermé
                    }
                }

            return ferme;
        }

        private static void Effacer(string fichier)
        {
            try { if (File.Exists(fichier)) File.Delete(fichier); }
            catch (Exception e) { Journal.Ecrire("Reste de l'ancien nom : " + Path.GetFileName(fichier), e); }
        }

        /// <summary>Enlève le dossier s'il est vide. S'il contient autre chose, on n'y touche pas.</summary>
        private static void Vider(string dossier)
        {
            try { if (Directory.Exists(dossier) && Directory.GetFileSystemEntries(dossier).Length == 0) Directory.Delete(dossier); }
            catch (Exception e) { Journal.Ecrire("Dossier de l'ancien nom", e); }
        }
    }

    /// <summary>
    /// Démarrage avec Windows, vu de l'interface. Interroger ou changer la tâche planifiée prend 0,2 s ou plus :
    /// c'est fait à côté, pour que la fenêtre n'attende jamais.
    /// </summary>
    internal static class DemarrageAuto
    {
        private static readonly object Verrou = new object();
        private static bool? _connu, _voulu;
        private static bool _occupe, _encore;
        private static Action<bool> _suite;

        // remplacés dans les essais
        public static Func<bool> Lire = () => Installation.DemarrerAvecWindows;
        public static Action<bool> Ecrire = v => Installation.DemarrerAvecWindows = v;

        /// <summary>Dernière réponse, ou dernier choix fait dans l'appli. Null tant que Windows n'a pas répondu.</summary>
        public static bool? Connu
        {
            get { lock (Verrou) return _connu; }
        }

        public static void Demander(Action<bool> suite)
        {
            Lancer(null, suite);
        }

        public static void Regler(bool oui, Action<bool> suite)
        {
            Lancer(oui, suite);
        }

        private static void Lancer(bool? voulu, Action<bool> suite)
        {
            lock (Verrou)
            {
                if (voulu != null) _connu = _voulu = voulu;
                if (suite != null) _suite = suite;
                _encore = true;
                if (_occupe) return;
                _occupe = true;
            }

            // Pas un fil d'arrière-plan : si on quitte juste après le clic, le choix est quand même enregistré.
            new Thread(Travailler) { Name = "Démarrage avec Windows" }.Start();
        }

        private static void Travailler()
        {
            while (true)
            {
                bool? voulu;
                lock (Verrou)
                {
                    voulu = _voulu;
                    _voulu = null;
                    _encore = false;
                }

                bool oui = false;
                try
                {
                    if (voulu != null) Ecrire(voulu.Value);
                    oui = Lire();
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Démarrage avec Windows", e);
                }

                Action<bool> suite;
                lock (Verrou)
                {
                    if (_encore) continue; // une autre demande est arrivée entre-temps : c'est sa réponse qui compte
                    _connu = oui;
                    _occupe = false;
                    suite = _suite;
                    _suite = null;
                }

                if (suite != null) suite(oui);
                return;
            }
        }
    }
}
