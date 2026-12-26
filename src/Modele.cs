using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Alize
{
    /// <summary>Façon de régler les ventilos. « Bios » : Alizé ne touche à rien.</summary>
    internal enum Mode { Bios, Silencieux, Equilibre, Performance, Perso }

    /// <summary>Température suivie par un ventilo.</summary>
    internal enum Source { PlusChaud, Processeur, CarteGraphique }

    internal enum Famille { Processeur, CarteGraphique, CarteMere, Stockage }

    // ------------------------------------------------------------------
    // Ce que le matériel nous donne
    // ------------------------------------------------------------------

    internal sealed class CapteurTemp
    {
        public string Id;
        public string Nom;
        public string Materiel;
        public Famille Famille;
        public float? Valeur;
        public int Rang; // départage deux cartes graphiques : la plus petite valeur gagne
    }

    internal sealed class CapteurTours
    {
        public string Id;
        public string Nom;
        public float? Tours;
        public bool Graphique;
    }

    internal sealed class SortieVentilo
    {
        public string Id;
        public string Nom;
        public float? Pourcent; // null quand c'est le BIOS qui règle

        /// <summary>Les prises de la carte graphique ne se vérifient pas et ne se mettent jamais à fond en cas de panne : la carte sait se débrouiller seule.</summary>
        public static bool EstGraphique(string id)
        {
            return id != null && id.StartsWith("/gpu", StringComparison.Ordinal);
        }
    }

    /// <summary>Charge, watts et mémoire vidéo. Null quand le PC ne donne pas l'information.</summary>
    internal sealed class DetailsPc
    {
        public float? ChargeCpu, WattsCpu, MhzCpu; // le cœur le plus rapide
        public float? ChargeGpu, WattsGpu;
        public float? MemoireGpu, MemoireGpuTotale; // en Go
        public int Rang = int.MaxValue;             // carte graphique retenue : la plus petite valeur gagne
    }

    internal sealed class EtatBatterie
    {
        public float? Niveau;     // en %
        public float? Capacite;   // ce qu'elle garde par rapport au premier jour, en %
        public bool Branchee, EnCharge;
        public float? Minutes;    // temps restant sans le chargeur, estimé par Windows
    }

    internal sealed class Disque
    {
        public string Nom;
        public float? Temperature;
        public float? Vie; // en %, null si le disque ne le dit pas
    }

    internal sealed class InfosPc
    {
        public string Fabricant = "";
        public string Carte = "";
        public string Processeur = "";
        public string CarteGraphique = "";
        public string Puces = "";
    }

    // ------------------------------------------------------------------
    // Réglages enregistrés
    // ------------------------------------------------------------------

    [DataContract]
    internal sealed class PointCourbe
    {
        [DataMember] public float T;
        [DataMember] public float P;

        public PointCourbe() { }

        public PointCourbe(float t, float p)
        {
            T = t;
            P = p;
        }
    }

    [DataContract]
    internal sealed class ReglageVentilo
    {
        [DataMember] public string Id;
        [DataMember] public string IdTours;
        [DataMember] public string Nom;
        [DataMember] public int Source;
        [DataMember] public bool Gere = true;
        [DataMember] public bool Repond;
        [DataMember] public float ToursMax;
        [DataMember] public bool CourbeAPart;
        [DataMember] public List<PointCourbe> Courbe;
        [DataMember] public int Fixe; // en %, à la place de sa courbe ; 0 : il suit sa courbe

        [OnDeserializing]
        private void AvantLecture(StreamingContext c)
        {
            Gere = true;
        }

        public ReglageVentilo Copie()
        {
            var v = (ReglageVentilo)MemberwiseClone();
            v.Courbe = Courbe == null ? null : Courbe.Select(p => new PointCourbe(p.T, p.P)).ToList();
            return v;
        }
    }

    [DataContract]
    internal sealed class Reglages
    {
        [DataMember(Order = 0)] public string Appli = "Alizé"; // reconnaît nos fichiers à l'import
        [DataMember] public int AvisPoussiere;                    // jour du dernier message, pour ne pas le répéter
        [DataMember] public int TypePc;             // 0 : pas encore détecté, 1 : tour, 2 : portable
        [DataMember] public string CodeLangue = ""; // « fr », « en », ou vide pour suivre Windows
        [DataMember] public int Mode;
        [DataMember] public bool ResterPresHorloge = true;
        [DataMember] public bool Alerte = true;
        [DataMember] public int SeuilAlerte = 85;
        [DataMember] public int VitesseMini = 30;
        [DataMember] public string Theme = "transparent"; // ou « classique »
        [DataMember] public bool FondFloute;        // transparent : Windows floute ce qu'il y a derrière
        [DataMember] public int Taille = 100;       // de l'interface, en %
        [DataMember] public bool Sons = true;
        [DataMember] public int MiniX = int.MinValue, MiniY = int.MinValue; // place de la petite fenêtre
        [DataMember] public string SansVerre = "";  // version de Windows qui a refusé la transparence
        [DataMember] public string AvecVerre = "";  // version de Windows où on l'a vue marcher
        [DataMember] public int Couleur = 3;
        [DataMember] public bool ModeJeu;
        [DataMember] public int ModeEnJeu = (int)Alize.Mode.Performance;
        [DataMember] public List<ReglageJeu> Jeux;  // un mode choisi pour un jeu précis
        [DataMember] public bool Frais;             // portable : le processeur ne dépasse plus sa vitesse de base
        [DataMember] public bool FraisAverti;       // la perte de puissance a été expliquée et acceptée
        [DataMember] public bool ChercherMaj = true;
        [DataMember] public string MajVue = "";     // dernière version annoncée près de l'horloge
        [DataMember] public bool ModeNuit;
        [DataMember] public int NuitDebut = 22;
        [DataMember] public int NuitFin = 7;
        [DataMember] public bool AffichageJeu;
        [DataMember] public int CoinAffichage = 1;
        [DataMember] public string CapteurCarteMere = "";
        [DataMember] public string CarteVerifiee = "";
        [DataMember] public List<PointCourbe> CourbePerso;
        [DataMember] public int Fixe = 50;          // mode Perso : vitesse fixe en % (simple), ou 0 pour suivre la courbe (avancé)
        [DataMember] public List<ReglageVentilo> Ventilos;
        [DataMember] public bool GraphiqueEnMarche;     // les ventilos de la carte graphique ne s'arrêtent plus au repos
        [DataMember] public int VitesseGraphique = 30;  // leur vitesse la plus basse, en %

        [OnDeserializing]
        private void AvantLecture(StreamingContext c)
        {
            // Le lecteur JSON n'appelle pas le constructeur : on remet les valeurs par défaut.
            ResterPresHorloge = true;
            Alerte = true;
            SeuilAlerte = 85;
            VitesseMini = 30;
            Theme = "transparent";
            Taille = 100;
            Sons = true;
            SansVerre = AvecVerre = "";
            MiniX = MiniY = int.MinValue;
            ChercherMaj = true;
            MajVue = "";
            Couleur = 3;
            ModeEnJeu = (int)Alize.Mode.Performance;
            NuitDebut = 22;
            NuitFin = 7;
            CoinAffichage = 1;
            CapteurCarteMere = "";
            CarteVerifiee = "";
            CodeLangue = "";
            VitesseGraphique = 30;
            Fixe = 0; // fichier d'avant la 0.6.4 : il suivait une courbe, on la garde
        }

        /// <summary>Sur un portable, le fabricant règle les ventilos : Alizé n'y touche jamais.</summary>
        public bool Portable { get { return TypePc == 2; } }

        /// <summary>Change le type de PC. Un portable chauffe normalement plus : le seuil d'alerte suit, sauf s'il a été choisi.</summary>
        public void ChoisirType(bool portable)
        {
            TypePc = portable ? 2 : 1;
            if (portable && SeuilAlerte == 85) SeuilAlerte = 95;
            else if (!portable && SeuilAlerte == 95) SeuilAlerte = 85;
        }

        public Reglages()
        {
            Assainir();
        }

        /// <summary>Lit un fichier choisi par l'utilisateur. Null si ce n'est pas un fichier de réglages.</summary>
        public static Reglages Importer(string chemin)
        {
            try
            {
                if (new FileInfo(chemin).Length > 1024 * 1024) return null;
            }
            catch (Exception)
            {
                return null;
            }

            Reglages r = Fichiers.LireJson<Reglages>(chemin);
            if (r == null || (r.Appli != "Alizé" && r.Appli != AncienNom.Nom)) return null;
            r.Assainir();
            return r;
        }

        /// <summary>Remet dans les clous tout ce qui vient du fichier : il a pu être modifié ou abîmé.</summary>
        public void Assainir()
        {
            Appli = "Alizé";
            if (AvisPoussiere < 0) AvisPoussiere = 0;
            if (!Enum.IsDefined(typeof(Mode), Mode)) Mode = (int)Alize.Mode.Bios;
            SeuilAlerte = Borner(SeuilAlerte, 60, 100);
            TypePc = Borner(TypePc, 0, 2);
            if (CodeLangue != "fr" && CodeLangue != "en") CodeLangue = "";
            VitesseMini = Borner(VitesseMini, (int)Courbes.Plancher, 60);
            Theme = Theme == "sombre" || Theme == "classique" ? "classique" : "transparent"; // « sombre » jusqu'à la 0.3
            Taille = Borner((int)Math.Round(Taille / 10.0) * 10, 90, 120);
            if (SansVerre == null) SansVerre = "";
            if (AvecVerre == null) AvecVerre = "";
            if (Couleur < 0 || Couleur > 4) Couleur = 3;
            if (!Enum.IsDefined(typeof(Mode), ModeEnJeu)) ModeEnJeu = (int)Alize.Mode.Performance;
            if (MajVue == null) MajVue = "";
            Jeux = (Jeux ?? new List<ReglageJeu>()).Where(j => j != null && !string.IsNullOrEmpty(j.Cle)).GroupBy(j => j.Cle).Select(g => g.First()).Take(100).ToList();
            foreach (ReglageJeu j in Jeux)
            {
                if (j.Mode != -1 && (j.Mode == 0 || !Enum.IsDefined(typeof(Mode), j.Mode))) j.Mode = -1;
                if (j.Frais < -1 || j.Frais > 1) j.Frais = -1;
                if (j.Nom == null) j.Nom = j.Cle;
            }

            NuitDebut = Borner(NuitDebut, 0, 23);
            NuitFin = Borner(NuitFin, 0, 23);
            CoinAffichage = Borner(CoinAffichage, 0, 3);
            if (CapteurCarteMere == null) CapteurCarteMere = "";
            if (CarteVerifiee == null) CarteVerifiee = "";
            CourbePerso = Courbes.Assainir(CourbePerso);
            Fixe = Fixe <= 0 ? 0 : Borner(Fixe, (int)Courbes.Plancher, 100);
            VitesseGraphique = Borner(VitesseGraphique, (int)Courbes.Plancher, 100);
            Ventilos = (Ventilos ?? new List<ReglageVentilo>())
                .Where(v => v != null && !string.IsNullOrEmpty(v.Id))
                .GroupBy(v => v.Id).Select(g => g.First()).ToList();
            foreach (ReglageVentilo v in Ventilos)
            {
                if (!Enum.IsDefined(typeof(Source), v.Source)) v.Source = (int)Alize.Source.PlusChaud;
                if (float.IsNaN(v.ToursMax) || v.ToursMax < 0 || v.ToursMax > 20000) v.ToursMax = 0;
                if (v.Courbe != null) v.Courbe = Courbes.Assainir(v.Courbe);
                if (v.Courbe == null) v.CourbeAPart = false;
                v.Fixe = v.Fixe <= 0 ? 0 : Borner(v.Fixe, (int)Courbes.Plancher, 100);
                v.Nom = (v.Nom ?? "").Trim();
                if (v.Nom.Length > 30) v.Nom = v.Nom.Substring(0, 30);
            }
        }

        /// <summary>Ce qui a été choisi pour ce jeu, ou null.</summary>
        public ReglageJeu Jeu(string cle)
        {
            return string.IsNullOrEmpty(cle) ? null : Jeux.FirstOrDefault(j => j.Cle == cle);
        }

        public ReglageVentilo Ventilo(string id)
        {
            return Ventilos.FirstOrDefault(v => v.Id == id);
        }

        public Reglages Copie()
        {
            var r = (Reglages)MemberwiseClone();
            r.CourbePerso = CourbePerso.Select(p => new PointCourbe(p.T, p.P)).ToList();
            r.Ventilos = Ventilos.Select(v => v.Copie()).ToList();
            r.Jeux = Jeux.Select(j => j.Copie()).ToList();
            return r;
        }

        private static int Borner(int v, int min, int max)
        {
            return v < min ? min : v > max ? max : v;
        }

        // --- lecture et écriture -----------------------------------------

        public static Reglages Lire(string chemin)
        {
            Reglages r = Fichiers.LireJson<Reglages>(chemin) ?? new Reglages();
            r.Assainir();
            if (r.TypePc == 0) r.ChoisirType(Systeme.Batterie);
            return r;
        }

        public bool Enregistrer(string chemin)
        {
            return Fichiers.EcrireJson(chemin, this);
        }

        /// <summary>
        /// Reprend des réglages enregistrés. La liste des ventilos n'est reprise que si elle vient de la même carte mère.
        /// </summary>
        public void Reprendre(Reglages autre, string carteDici)
        {
            autre.Assainir();
            Mode = autre.Mode;
            CodeLangue = autre.CodeLangue;
            ResterPresHorloge = autre.ResterPresHorloge;
            Alerte = autre.Alerte;
            SeuilAlerte = autre.SeuilAlerte;
            VitesseMini = autre.VitesseMini;
            Theme = autre.Theme;
            FondFloute = autre.FondFloute;
            Taille = autre.Taille;
            Sons = autre.Sons;
            Couleur = autre.Couleur;
            ModeJeu = autre.ModeJeu;
            ModeEnJeu = autre.ModeEnJeu;
            Jeux = autre.Jeux.Select(j => j.Copie()).ToList();
            Frais = autre.Frais;
            FraisAverti = FraisAverti || autre.FraisAverti;
            ChercherMaj = autre.ChercherMaj;
            ModeNuit = autre.ModeNuit;
            NuitDebut = autre.NuitDebut;
            NuitFin = autre.NuitFin;
            AffichageJeu = autre.AffichageJeu;
            CoinAffichage = autre.CoinAffichage;
            CourbePerso = autre.CourbePerso.Select(p => new PointCourbe(p.T, p.P)).ToList();
            Fixe = autre.Fixe;
            GraphiqueEnMarche = autre.GraphiqueEnMarche;
            VitesseGraphique = autre.VitesseGraphique;
            if (autre.CarteVerifiee.Length > 0 && autre.CarteVerifiee == carteDici)
            {
                CarteVerifiee = autre.CarteVerifiee;
                CapteurCarteMere = autre.CapteurCarteMere;
                Ventilos = autre.Ventilos.Select(v => v.Copie()).ToList();
            }

            Assainir();
        }
    }

    // ------------------------------------------------------------------
    // Photo de l'état du PC, envoyée à l'interface à chaque tour
    // ------------------------------------------------------------------

    internal sealed class Mesure
    {
        public Famille Famille;
        public string Nom = "";
        public float? Valeur;
        public float? Max;
        public float[] Historique = new float[0];
    }

    internal enum EtatVentilo { Bios, Regle, NeRepondPas, Arrete, Carte }

    internal sealed class VueVentilo
    {
        public string Id;
        public string Nom;
        public float? Tours;
        public float? Pourcent;
        public EtatVentilo Etat;
        public bool Graphique; // ceux de la carte graphique
    }

    /// <summary>Pourquoi le mode en cours n'est pas forcément celui que l'utilisateur a choisi.</summary>
    internal enum Raison { Choisi, Jeu, Nuit, CeJeu }

    internal sealed class Instantane
    {
        public bool Pret;
        public string Erreur;
        public string Avertissement;
        public string Conflit;
        public Mode Mode;             // choisi par l'utilisateur
        public Mode ModeEffectif;     // vraiment appliqué en ce moment
        public Raison Raison;
        public bool EnJeu;
        public bool Portable;
        public bool FraisVoulu;       // choisi par l'utilisateur
        public bool FraisActif;       // vraiment en place en ce moment
        public bool FraisParJeu;      // décidé par le jeu en cours
        public bool FraisRefuse, FraisSansEffet;
        public List<JeuVu> Jeux = new List<JeuVu>(); // les jeux déjà lancés, le plus récent d'abord
        public string NomJeu = "";
        public string CleJeu = ""; // son programme, en minuscules
        public DetailsPc Details = new DetailsPc();
        public List<Disque> Disques = new List<Disque>();
        public EtatBatterie Batterie;                          // null sur une tour
        public List<Gourmand> Gourmands = new List<Gourmand>(); // ce qui fait travailler le processeur
        public Bilan DernierePartie;
        public EtatPoussiere Poussiere = new EtatPoussiere();
        public EtatEssai Essai = new EtatEssai();
        public string Carte = "";     // signature de la carte mère de ce PC
        public bool Verifie;          // la vérification des ventilos a déjà été faite sur cette carte
        public int NombreReglables;
        public bool GraphiqueReglable; // la carte graphique laisse régler ses ventilos
        public bool GraphiqueRefuse;   // elle l'a laissé croire, mais ils n'obéissent pas
        public InfosPc Infos = new InfosPc();
        public Mesure[] Mesures = new Mesure[0];
        public List<VueVentilo> Ventilos = new List<VueVentilo>();
        public List<CapteurTemp> CapteursCarteMere = new List<CapteurTemp>();
        public string CapteurCarteMere = "";
        public bool VerificationEnCours;
        public float Avancement;
        public float VentMoyen;    // 0 à 1, pour l'animation

        public Mesure Mesure(Famille f)
        {
            return Mesures.FirstOrDefault(m => m.Famille == f);
        }
    }

    // ------------------------------------------------------------------
    // Outils communs
    // ------------------------------------------------------------------

    internal static class Dossiers
    {
        public static string Donnees = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Alize");

        public static string Reglages { get { return Path.Combine(Donnees, "reglages.json"); } }
        public static string Historique { get { return Path.Combine(Donnees, "historique.csv"); } }
        public static string Parties { get { return Path.Combine(Donnees, "parties.json"); } }
        public static string Poussiere { get { return Path.Combine(Donnees, "poussiere.json"); } }
        public static string Essais { get { return Path.Combine(Donnees, "essais.json"); } }
        public static string Jeux { get { return Path.Combine(Donnees, "jeux.json"); } }
        public static string Frais { get { return Path.Combine(Donnees, "frais.json"); } }
        public static string Session { get { return Path.Combine(Donnees, "session.txt"); } }
        public static string Journal { get { return Path.Combine(Donnees, "journal.txt"); } }
    }

    internal static class Journal
    {
        private static readonly object Verrou = new object();

        public static void Ecrire(string texte, Exception e = null)
        {
            try
            {
                lock (Verrou)
                {
                    Directory.CreateDirectory(Dossiers.Donnees);
                    var f = new FileInfo(Dossiers.Journal);
                    if (f.Exists && f.Length > 200 * 1024) f.Delete();
                    string ligne = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + texte;
                    if (e != null) ligne += " : " + e.GetType().Name + " " + e.Message + Environment.NewLine + e.StackTrace;
                    File.AppendAllText(Dossiers.Journal, ligne + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // Le journal ne doit jamais faire tomber l'appli.
            }
        }
    }

    /// <summary>Lecture et écriture de petits fichiers, sans jamais laisser un fichier à moitié écrit.</summary>
    internal static class Fichiers
    {
        public static T LireJson<T>(string chemin) where T : class
        {
            try
            {
                if (!File.Exists(chemin)) return null;
                using (FileStream f = File.OpenRead(chemin))
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(f);
            }
            catch (Exception e)
            {
                Journal.Ecrire("Fichier illisible : " + Path.GetFileName(chemin), e);
                return null;
            }
        }

        public static bool EcrireJson<T>(string chemin, T valeur)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(chemin));
                string provisoire = chemin + ".nouveau";
                using (FileStream f = File.Create(provisoire))
                    new DataContractJsonSerializer(typeof(T)).WriteObject(f, valeur);
                if (File.Exists(chemin)) File.Delete(chemin);
                File.Move(provisoire, chemin);
                return true;
            }
            catch (Exception e)
            {
                Journal.Ecrire("Fichier non écrit : " + Path.GetFileName(chemin), e);
                return false;
            }
        }
    }

    /// <summary>Noms du matériel, sans ce qui n'aide pas à le reconnaître.</summary>
    internal static class NomsCourts
    {
        /// <summary>« AMD Ryzen 5 5600H with Radeon Graphics » devient « Ryzen 5 5600H ».</summary>
        public static string Puce(string nom)
        {
            foreach (string s in new[] { "Intel ", "AMD ", "NVIDIA ", "GeForce ", "Radeon " })
                if (nom.StartsWith(s, StringComparison.OrdinalIgnoreCase)) nom = nom.Substring(s.Length);
            foreach (string s in new[] { " with ", " w/ ", " CPU", " @ ", " Processor", " Laptop GPU" })
            {
                int i = nom.IndexOf(s, StringComparison.OrdinalIgnoreCase);
                if (i > 3) nom = nom.Substring(0, i);
            }

            return nom;
        }

        /// <summary>« WDC PC SN730 SDBPNTY-512G-1101 » devient « WDC PC SN730 » : la fin est une référence d'usine.</summary>
        public static string Disque(string nom)
        {
            int avec = nom.IndexOf(" with ", StringComparison.OrdinalIgnoreCase);
            if (avec > 3) nom = nom.Substring(0, avec);
            string[] mots = nom.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var garde = new List<string>();
            for (int i = 0; i < mots.Length; i++)
            {
                string m = mots[i];
                int tiret = m.IndexOf('-');
                bool reference = tiret > 4 && m.Length >= 9 && m.Any(char.IsDigit);
                if (reference && garde.Count >= 2) continue;
                garde.Add(reference ? m.Substring(0, tiret) : m);
            }

            return garde.Count == 0 ? nom : string.Join(" ", garde.ToArray());
        }
    }

    /// <summary>Un jeu déjà lancé sur ce PC.</summary>
    [DataContract]
    internal sealed class JeuVu
    {
        [DataMember] public string Cle;  // le nom de son programme : le titre de sa fenêtre peut changer
        [DataMember] public string Nom;
        [DataMember] public long Vu;     // minutes depuis 1970
    }

    /// <summary>Le mode choisi pour un jeu. -1 : comme d'habitude.</summary>
    [DataContract]
    internal sealed class ReglageJeu
    {
        [DataMember] public string Cle;
        [DataMember] public string Nom;
        [DataMember] public int Mode = -1;   // ventilos, sur une tour
        [DataMember] public int Frais = -1;  // 0 Normal, 1 Frais, sur un portable

        [OnDeserializing]
        private void AvantLecture(StreamingContext c)
        {
            Mode = Frais = -1;
        }

        public ReglageJeu Copie()
        {
            return (ReglageJeu)MemberwiseClone();
        }
    }

    /// <summary>Un test de refroidissement déjà fait, gardé pour comparer le suivant.</summary>
    [DataContract]
    internal sealed class EssaiGarde
    {
        [DataMember] public string Quand; // jour et heure, au format international
        [DataMember] public int Mode;
        [DataMember] public bool Portable, Frais;
        [DataMember] public float Degres;

        public DateTime Date
        {
            get
            {
                DateTime d;
                return DateTime.TryParseExact(Quand, "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue;
            }
        }
    }

    internal static class Francais
    {
        private static readonly CultureInfo Fr = Preparer("fr-FR", "\u00A0"), En = Preparer("en-GB", ",");

        public static CultureInfo Culture { get { return Langue.Anglais ? En : Fr; } }

        private static CultureInfo Preparer(string nom, string milliers)
        {
            // Windows sépare les milliers français par une espace fine, absente de notre police : on prend l'espace insécable ordinaire.
            var c = new CultureInfo(nom);
            c.NumberFormat.NumberGroupSeparator = milliers;
            return c;
        }

        public static string Heure(int h)
        {
            return Langue.Anglais ? h.ToString("00") + ":00" : h + " h";
        }

        public static string Duree(double minutes)
        {
            int m = (int)Math.Round(minutes);
            if (m < 1) return Langue.T("moins d'une minute");
            if (m < 60) return m + " min";
            return m / 60 + " h" + (m % 60 == 0 ? "" : " " + (m % 60).ToString("00"));
        }

        public static string Degres(float? t)
        {
            return t.HasValue ? Math.Round(t.Value).ToString("0", Culture) + "°" : "–";
        }

        public static string Tours(float? t)
        {
            return t.HasValue ? Math.Round(t.Value).ToString("#,0", Culture) + Langue.T(" tr/min") : "–";
        }

        /// <summary>Traduit le nom technique d'une prise de ventilo.</summary>
        public static string NomVentilo(string brut)
        {
            string n = (brut ?? "").Trim();
            string bas = n.ToLowerInvariant();
            string numero = new string(n.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());

            if (bas.Contains("pump") && !bas.Contains("fan")) return (Langue.T("Pompe") + " " + numero).Trim();
            if (bas.StartsWith("cpu opt") || bas.StartsWith("cpu fan #2") || bas.StartsWith("cpu fan 2")) return Langue.T("Processeur, 2e prise");
            if (bas.StartsWith("cpu")) return Langue.T("Ventirad du processeur");
            if (bas.StartsWith("system fan") || bas.StartsWith("chassis fan") || bas.StartsWith("case fan") || bas.StartsWith("sys fan"))
                return (Langue.T("Ventilo boîtier") + " " + numero).Trim() + (bas.Contains("pump") ? Langue.T(" ou pompe") : "");
            if (bas.StartsWith("fan")) return (Langue.T("Ventilo") + " " + numero).Trim();
            return n.Length == 0 ? Langue.T("Ventilo") : n;
        }

        public static string NomMode(Mode m)
        {
            switch (m)
            {
                case Mode.Silencieux: return Langue.T("Silencieux");
                case Mode.Equilibre: return Langue.T("Équilibré");
                case Mode.Performance: return Langue.T("Performance");
                case Mode.Perso: return Langue.T("Perso");
                default: return Langue.T("BIOS");
            }
        }

        public static string NomFamille(Famille f)
        {
            switch (f)
            {
                case Famille.Processeur: return Langue.T("Processeur");
                case Famille.CarteGraphique: return Langue.T("Carte graphique");
                case Famille.CarteMere: return Langue.T("Carte mère");
                default: return Langue.T("Stockage");
            }
        }

        public static string NomSource(Source s)
        {
            switch (s)
            {
                case Source.Processeur: return Langue.T("Processeur");
                case Source.CarteGraphique: return Langue.T("Carte graphique");
                default: return Langue.T("Le plus chaud");
            }
        }
    }
}
