using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Alize
{
    /// <summary>Une version publiée, plus récente que celle-ci.</summary>
    internal sealed class Sortie
    {
        public string Version, Adresse, Empreinte;
        public long Taille;
    }

    /// <summary>Où en est la mise à jour, pour l'accueil.</summary>
    internal sealed class EtatMaj
    {
        public Sortie Sortie;
        public int? Avancement; // en %, pendant le téléchargement
        public string Erreur;
    }

    /// <summary>
    /// Demande à GitHub s'il existe une version plus récente, et la télécharge quand on clique.
    /// Alizé tourne en administrateur : le fichier est donc rangé dans Program Files, où un autre programme ne peut pas
    /// l'échanger, et il n'est lancé que si sa taille, son empreinte et sa version sont celles annoncées.
    /// </summary>
    internal static class MiseAJour
    {
        private const string NomFichier = "Alize.exe";
        private const long TailleMaxi = 80L * 1024 * 1024;

        // Remplacés dans les essais par un serveur local.
        internal static string Api = "https://api.github.com/repos/", Site = "https://github.com/";
        internal static string Depot = LireDepot();

        /// <summary>Le nom du dépôt est écrit dans ressources/depot.txt au moment de fabriquer l'appli. Sans lui, tout ça reste caché.</summary>
        public static bool Possible { get { return Depot.Length > 0; } }

        public static string Fichier { get { return Path.Combine(Installation.Dossier, "Alize-nouvelle.exe"); } }

        private static string LireDepot()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("depot.txt"))
                {
                    if (s == null) return "";
                    using (var r = new StreamReader(s, Encoding.UTF8)) return Valider(r.ReadToEnd());
                }
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// <summary>« compte/depot », ou rien. L'adresse complète est acceptée aussi, puisque c'est elle qu'on copie.</summary>
        internal static string Valider(string texte)
        {
            foreach (string ligne in (texte ?? "").Split('\n'))
            {
                string l = ligne.Trim().TrimEnd('/');
                if (l.Length == 0 || l.StartsWith("#", StringComparison.Ordinal)) continue;
                Match m = Regex.Match(l, @"^(?:https://github\.com/)?([A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9._-]{1,100})$");
                return m.Success ? m.Groups[1].Value : "";
            }

            return "";
        }

        [DataContract]
        private sealed class Reponse
        {
            [DataMember(Name = "tag_name")] public string Etiquette = null;
            [DataMember(Name = "draft")] public bool Brouillon = false;
            [DataMember(Name = "prerelease")] public bool Essai = false;
            [DataMember(Name = "assets")] public List<Piece> Pieces = null;
        }

        [DataContract]
        private sealed class Piece
        {
            [DataMember(Name = "name")] public string Nom = null;
            [DataMember(Name = "size")] public long Taille = 0;
            [DataMember(Name = "digest")] public string Empreinte = null;
            [DataMember(Name = "browser_download_url")] public string Adresse = null;
        }

        internal static Version Numero(string v)
        {
            Version n;
            v = (v ?? "").Trim().TrimStart('v', 'V');
            return Version.TryParse(v, out n) ? new Version(n.Major, n.Minor, Math.Max(0, n.Build)) : null;
        }

        /// <summary>Lit la réponse de GitHub. Null si rien de plus récent, ou si la version publiée n'est pas complète.</summary>
        internal static Sortie Lire(Stream json, string ici)
        {
            var r = (Reponse)new DataContractJsonSerializer(typeof(Reponse)).ReadObject(json);
            Version n = r == null || r.Brouillon || r.Essai ? null : Numero(r.Etiquette), moi = Numero(ici);
            if (n == null || moi == null || n <= moi || r.Pieces == null) return null;
            Piece p = r.Pieces.FirstOrDefault(x => x != null && string.Equals(x.Nom, NomFichier, StringComparison.OrdinalIgnoreCase));
            if (p == null || p.Taille <= 0 || p.Taille > TailleMaxi || p.Adresse == null) return null;
            if (!p.Adresse.StartsWith(Site + Depot + "/releases/download/", StringComparison.OrdinalIgnoreCase)) return null;
            Match m = Regex.Match(p.Empreinte ?? "", "^sha256:([0-9a-fA-F]{64})$");
            if (!m.Success) return null; // sans empreinte, on ne pourrait pas vérifier le fichier
            return new Sortie { Version = n.Build > 0 ? n.ToString(3) : n.ToString(2), Adresse = p.Adresse, Taille = p.Taille, Empreinte = m.Groups[1].Value.ToLowerInvariant() };
        }

        private static HttpWebRequest Demande(string adresse)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2, même sur un Windows mal réglé
            var d = (HttpWebRequest)WebRequest.Create(adresse);
            d.UserAgent = "Alize/" + Programme.Version; // GitHub refuse une demande sans nom
            d.Timeout = d.ReadWriteTimeout = 20000;
            return d;
        }

        /// <summary>
        /// Faut-il chercher ? Quand on ouvre la fenêtre, au plus une fois par heure ; près de l'horloge, une fois par jour.
        /// </summary>
        internal static bool Due(DateTime maintenant, DateTime derniere, bool ouverte)
        {
            return maintenant < derniere || maintenant - derniere >= TimeSpan.FromHours(ouverte ? 1 : 24);
        }

        /// <summary>Null s'il n'y a rien de nouveau, ou pas d'Internet.</summary>
        public static Sortie Chercher()
        {
            bool joint;
            return Chercher(out joint);
        }

        /// <param name="joint">Faux si GitHub n'a pas donné de vraie réponse : on ne peut pas dire « tu es à jour ».</param>
        public static Sortie Chercher(out bool joint)
        {
            joint = false;
            if (!Possible) return null;
            try
            {
                HttpWebRequest d = Demande(Api + Depot + "/releases/latest");
                d.Accept = "application/vnd.github+json";
                using (WebResponse r = d.GetResponse())
                using (Stream s = r.GetResponseStream())
                {
                    Sortie trouvee = Lire(s, Programme.Version);
                    joint = true;
                    return trouvee;
                }
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                joint = r != null && r.StatusCode == HttpStatusCode.NotFound;
                if (r != null && r.StatusCode != HttpStatusCode.NotFound) Journal.Ecrire("Recherche d'une nouvelle version : GitHub répond " + (int)r.StatusCode);
                return null; // hors ligne ou rien de publié : ce n'est pas un problème
            }
            catch (Exception e)
            {
                Journal.Ecrire("Recherche d'une nouvelle version", e);
                return null;
            }
        }

        /// <summary>Télécharge et vérifie. Renvoie null si le fichier est prêt, sinon ce qui n'a pas marché.</summary>
        public static string Telecharger(Sortie s, string vers, Action<int> avancement)
        {
            try
            {
                long total = 0;
                using (SHA256 h = SHA256.Create())
                {
                    using (WebResponse r = Demande(s.Adresse).GetResponse())
                    using (Stream source = r.GetResponseStream())
                    using (FileStream f = File.Create(vers))
                    {
                        var tampon = new byte[64 * 1024];
                        int n, dit = -1;
                        while ((n = source.Read(tampon, 0, tampon.Length)) > 0)
                        {
                            total += n;
                            if (total > s.Taille) break;
                            f.Write(tampon, 0, n);
                            int p = (int)(total * 100 / s.Taille);
                            if (p == dit) continue;
                            dit = p;
                            avancement(p);
                        }
                    }

                    string empreinte = "";
                    if (total == s.Taille)
                        using (FileStream f = File.OpenRead(vers)) empreinte = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                    if (empreinte != s.Empreinte)
                    {
                        Effacer(vers);
                        Journal.Ecrire("Mise à jour refusée : le fichier reçu n'est pas celui annoncé");
                        return Langue.T("Le fichier reçu est abîmé. Rien n'a changé, réessaie plus tard.");
                    }
                }

                string v = Installation.VersionDe(vers);
                if (Systeme.Windows && v != s.Version)
                {
                    Effacer(vers);
                    Journal.Ecrire("Mise à jour refusée : version " + (v ?? "inconnue") + " au lieu de " + s.Version);
                    return Langue.T("Le fichier publié n'est pas la bonne version. Rien n'a changé.");
                }

                return null;
            }
            catch (Exception e)
            {
                Effacer(vers);
                Journal.Ecrire("Téléchargement de la mise à jour", e);
                return Langue.T("Le téléchargement n'a pas marché. Vérifie ta connexion et réessaie.");
            }
        }

        /// <summary>Enlève l'installateur une fois la mise à jour faite.</summary>
        public static void Nettoyer()
        {
            Effacer(Fichier);
        }

        private static void Effacer(string fichier)
        {
            try { if (File.Exists(fichier)) File.Delete(fichier); }
            catch (Exception) { /* encore ouvert : on réessaie au prochain passage */ }
        }
    }
}
