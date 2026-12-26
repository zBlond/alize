using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Alizé")]
[assembly: AssemblyDescription("Températures et ventilos du PC")]
[assembly: AssemblyProduct("Alizé")]
[assembly: AssemblyCompany("zBlond")]
[assembly: AssemblyVersion("0.6.6.0")]
[assembly: AssemblyFileVersion("0.6.6.0")]
[assembly: ComVisible(false)]
// N'aller chercher les DLL de Windows que dans Windows, jamais dans le dossier où l'exe a été téléchargé.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Alize
{
    internal static class Programme
    {
        public const string Version = "0.6.6";

        private const string NomInstance = @"Local\Alize.Instance";
        private const string NomMontrer = @"Local\Alize.Montrer";
        private const string NomFermer = @"Local\Alize.Fermer";

        private static readonly Dictionary<string, Assembly> Chargees = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        [STAThread]
        private static int Main(string[] args)
        {
            // Les bibliothèques sont rangées dans l'exe : un seul fichier à donner.
            AppDomain.CurrentDomain.AssemblyResolve += Resoudre;
            try
            {
                return Lancer(args);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Arrêt imprévu", e);
                MessageBox.Show(Langue.T("Alizé a rencontré un problème et doit se fermer.") + "\n\n" + e.Message, "Alizé", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Lancer(string[] args)
        {
            bool demo = args.Contains("--demo");
            if (!demo && !args.Contains("--gardien") && !args.Contains("--desinstaller")) AncienNom.Reprendre(false);
            Langue.Choisir(Reglages.Lire(Dossiers.Reglages).CodeLangue);

            int g = Array.IndexOf(args, "--gardien");
            if (g >= 0)
            {
                int pid;
                if (g + 1 < args.Length && int.TryParse(args[g + 1], out pid))
                    Gardien.Monter(pid, () => new LecteurLhm(LecteurLhm.Quoi.CarteMere), () => new LecteurLhm(LecteurLhm.Quoi.CarteGraphique), t => MessageBox.Show(t, "Alizé", MessageBoxButtons.OK, MessageBoxIcon.Warning));
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Contains("--desinstaller"))
            {
                DialogResult r = MessageBox.Show(
                    Langue.T("Désinstaller Alizé ?\n\nLes ventilos reviennent au réglage du BIOS. Le pilote PawnIO reste installé : si rien d'autre ne l'utilise, tu peux l'enlever dans les applications de Windows."),
                    "Alizé", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                if (r == DialogResult.OK) Installation.Desinstaller();
                return 0;
            }

            if (demo)
            {
                Dossiers.Donnees = Path.Combine(Path.GetTempPath(), "Alize-demo");
                if (!args.Contains("vide")) DonneesSimulees.Remplir(args.Contains("poussiere"));
                Demarrer(args, true, () =>
                {
                    if (args.Contains("erreur")) throw new InvalidOperationException("panne simulée");
                    var m = new MaterielSimule(true);
                    if (args.Contains("chaud")) m.CpuForce = 93;
                    if (args.Contains("tiede")) m.CpuForce = 81;
                    if (args.Contains("nu")) m.Deshabiller();
                    if (args.Contains("charge")) m.Remplir();
                    m.Joue = args.Contains("jeu");
                    if (Reglages.Lire(Dossiers.Reglages).Portable) m.EnPortable();
                    SuiviProgrammes.Exemple = new List<Gourmand>
                    {
                        new Gourmand { Nom = "Wallpaper Engine", Part = 12.4f }, new Gourmand { Nom = "Brave", Part = 6.2f }, new Gourmand { Nom = "Discord", Part = 1.4f }
                    };
                    return m;
                }, args.Contains("vrai-ecran") ? (IEcran)new EcranWindows() : new EcranSimule { Jeu = args.Contains("jeu") ? "Mon jeu" : null }, m => new ChargeSimulee((MaterielSimule)m));
                return 0;
            }

            // Lancé depuis Téléchargements ou une clé USB : on propose d'installer, on ne touche pas aux capteurs.
            if (!Installation.LanceeDepuisInstallation)
            {
                // Ce même fichier est déjà installé : on ouvre l'appli, au lieu de proposer de la réinstaller.
                if (!args.Contains("--reinstaller") && Installation.DejaInstallee())
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Installation.Exe) { UseShellExecute = false, WorkingDirectory = Installation.Dossier });
                    return 0;
                }

                Demarrer(args, false, null, null, null);
                return 0;
            }

            int a = Array.IndexOf(args, "--attendre");
            int precedent;
            if (a >= 0 && a + 1 < args.Length && int.TryParse(args[a + 1], out precedent)) AttendreFin(precedent);

            bool premiere;
            using (new Mutex(true, NomInstance, out premiere))
            {
                if (!premiere)
                {
                    if (Systeme.Windows) AllowSetForegroundWindow(-1); // sinon l'appli déjà ouverte clignoterait sans passer devant
                    Signaler(NomMontrer);
                    return 0;
                }

                Installation.Nettoyer();
                Demarrer(args, false, () => new LecteurLhm(), new EcranWindows(), m => new ChargeProcesseur());
            }

            return 0;
        }

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processus);

        private static void AttendreFin(int processus)
        {
            try
            {
                using (System.Diagnostics.Process p = System.Diagnostics.Process.GetProcessById(processus)) p.WaitForExit(10000);
            }
            catch (ArgumentException)
            {
                // Déjà fermé.
            }
        }

        private static void Demarrer(string[] args, bool demo, Func<IMateriel> fabrique, IEcran ecran, Func<IMateriel, ICharge> charge)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Journal.Ecrire("Interface", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Journal.Ecrire("Erreur non rattrapée", e.ExceptionObject as Exception);

            Echelle.Preparer(args);
            using (var f = new Fenetre(fabrique, demo, args, ecran, charge))
            {
                if (!demo && fabrique != null)
                {
                    Ecouter(NomMontrer, f.Montrer);
                    Ecouter(NomFermer, f.Quitter);
                }

                Application.Run(f);
            }
        }

        // --- une seule fenêtre Alizé à la fois --------------------------------

        private static void Ecouter(string nom, Action action)
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, nom);
            var fil = new Thread(() =>
            {
                while (true)
                {
                    signal.WaitOne();
                    try { action(); }
                    catch (Exception e) { Journal.Ecrire("Signal " + nom, e); }
                }
            }) { IsBackground = true };
            fil.Start();
        }

        private static void Signaler(string nom)
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(nom, out signal)) return;
            signal.Set();
            signal.Dispose();
        }

        public static void DemanderFermeture()
        {
            Signaler(NomFermer);
        }

        // --- bibliothèques incluses dans l'exe ------------------------------------

        private static Assembly Resoudre(object sender, ResolveEventArgs e)
        {
            string nom = new AssemblyName(e.Name).Name;
            lock (Chargees)
            {
                Assembly a;
                if (Chargees.TryGetValue(nom, out a)) return a;
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("lib." + nom + ".dll"))
                {
                    if (s == null) return null;
                    var octets = new byte[s.Length];
                    int lu = 0;
                    while (lu < octets.Length)
                    {
                        int n = s.Read(octets, lu, octets.Length - lu);
                        if (n <= 0) break;
                        lu += n;
                    }

                    a = Assembly.Load(octets);
                }

                Chargees[nom] = a;
                return a;
            }
        }
    }
}
