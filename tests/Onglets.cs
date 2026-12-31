using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Alize.Essais
{
    /// <summary>
    /// Passe d'un onglet à l'autre, dans tous les sens, en demandant un dessin au pire moment : pendant que la page se prépare.
    /// Windows le fait dès que l'interface attend quelque chose. L'écran doit garder l'ancienne page entière, puis montrer la nouvelle entière.
    /// </summary>
    internal static class Onglets
    {
        private const BindingFlags Prive = BindingFlags.Instance | BindingFlags.NonPublic;

        private static T Champ<T>(object o, string nom)
        {
            return (T)o.GetType().GetField(nom, Prive).GetValue(o);
        }

        private static int[] Image(Scene s)
        {
            var t = Champ<Toile>(s, "_toile");
            return Toile.Lire(t.Image, new Rectangle(0, 0, t.Image.Width, t.Image.Height));
        }

        private static int Differents(int[] a, int[] b)
        {
            if (a.Length != b.Length) return -1;
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) n++;
            return n;
        }

        private static void Laisser(int ms)
        {
            DateTime fin = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < fin)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
        }

        public static void Essayer()
        {
            foreach (bool portable in new[] { true, false })
                foreach (string theme in new[] { "classique", "verre" })
                    Essayer(portable, theme);
            Theme.Portable = false;
            Theme.Appliquer(new Reglages());
            Echelle.Adapter(Echelle.Largeur, Echelle.Hauteur);
        }

        /// <summary>Au clavier : la langue change avec les flèches (les pages sont refaites), et la ligne « Carte mère » s'ouvre avec Entrée.</summary>
        private static void Clavier(Fenetre f, Scene scene, MethodInfo aller, bool portable, string theme)
        {
            string ou = " (" + (portable ? "portable" : "tour") + ", " + theme + ")", faute = "";
            FieldInfo focus = typeof(Scene).GetField("_focus", Prive), clavier = typeof(Scene).GetField("_clavier", Prive), choix = typeof(Scene).GetField("_choix", Prive);
            MethodInfo touche = typeof(Scene).GetMethod("OnKeyDown", Prive);
            Action<Element, Keys> taper = (e, k) =>
            {
                focus.SetValue(scene, e);
                clavier.SetValue(scene, true);
                try { touche.Invoke(scene, new object[] { new KeyEventArgs(k) }); }
                catch (TargetInvocationException x) { faute = x.InnerException.ToString(); }
            };
            foreach (Keys k in new[] { Keys.Right, Keys.Left })
            {
                Page[] pages = Champ<Page[]>(f, "_pages");
                aller.Invoke(f, new object[] { pages.Length - 1 });
                taper(Champ<Segments>(pages[pages.Length - 1], "_langue"), k);
                Laisser(200);
                Programme.Verifier("Langue au clavier" + ou, faute == "" && Langue.Anglais == (k == Keys.Right), faute);
            }

            aller.Invoke(f, new object[] { 0 });
            Laisser(1300);
            var ligne = Champ<LigneChoix>(Champ<Page[]>(f, "_pages")[0], "_choixCapteur");
            taper(ligne, Keys.Enter);
            Programme.Verifier("Capteur de la carte mère au clavier" + ou, ligne.Visible && faute == "" && choix.GetValue(scene) != null, faute);
            taper(null, Keys.Escape);
            Programme.Verifier("Échap ferme la liste" + ou, faute == "" && choix.GetValue(scene) == null, faute);
        }

        private static void Essayer(bool portable, string theme)
        {
            Directory.CreateDirectory(Dossiers.Donnees);
            var r = new Reglages { TypePc = portable ? 2 : 1, Theme = theme };
            r.Enregistrer(Dossiers.Reglages);
            using (var f = new Fenetre(() => new MaterielSimule(true), true, new string[0], new EcranSimule(), null))
            {
                f.Show();
                Laisser(1500);
                var scene = Champ<Scene>(f, "_scene");
                var pages = Champ<Page[]>(f, "_pages");
                MethodInfo aller = typeof(Fenetre).GetMethod("Aller", Prive);
                Clavier(f, scene, aller, portable, theme);
                pages = Champ<Page[]>(f, "_pages"); // changer la langue les a refaites
                int glissent = 0, melanges = 0, retards = 0, pareils = 0, passages = 0, demandes = 0;
                string ou = "";
                int[] avant = null;
                Action<float> disposer = scene.DisposerFixes;
                scene.DisposerFixes = l =>
                {
                    disposer(l);
                    if (avant == null) return;
                    // la bande où se trouvaient les boutons, comme sur la vidéo du défaut, puis toute la fenêtre
                    foreach (Rectangle z in new[] { new Rectangle(0, scene.Height / 3, scene.Width / 2, 70), scene.ClientRectangle })
                    {
                        scene.Invalidate(z);
                        scene.Update();
                        demandes++;
                        int n = Differents(avant, Image(scene));
                        if (n == 0) continue;
                        melanges++;
                        if (ou.Length < 200) ou += scene.PageOuverte.GetType().Name + " " + n + " points ; ";
                    }
                };

                for (int de = 0; de < pages.Length; de++)
                    for (int vers = 0; vers < pages.Length; vers++)
                    {
                        if (de == vers) continue;
                        aller.Invoke(f, new object[] { de });
                        Laisser(400);
                        scene.Refresh();
                        avant = Image(scene);
                        aller.Invoke(f, new object[] { vers });
                        int[] depart = avant;
                        avant = null;
                        scene.Update();
                        int[] premiere = Image(scene);
                        scene.Rafraichir();
                        scene.Update();
                        if (Differents(premiere, Image(scene)) != 0) retards++;
                        if (Differents(premiere, depart) < 20000) pareils++;
                        if (scene.PageOuverte.Elements.Any(e => e.Animer(0.001f))) glissent++;
                        passages++;
                    }

                string qui = (portable ? "portable" : "tour") + ", " + theme;
                Programme.Verifier("Onglets, " + qui + " : tous les passages", passages == pages.Length * (pages.Length - 1) && demandes >= passages, passages + " passages, " + demandes + " dessins demandés");
                Programme.Verifier("Onglets, " + qui + " : jamais deux pages mélangées", melanges == 0, melanges + " sur " + demandes + " : " + ou);
                Programme.Verifier("Onglets, " + qui + " : la nouvelle page arrive entière", retards == 0, retards + " sur " + passages);
                Programme.Verifier("Onglets, " + qui + " : la page change vraiment", pareils == 0, pareils + " sur " + passages);
                Programme.Verifier("Onglets, " + qui + " : rien ne glisse sans clic", glissent == 0, glissent + " sur " + passages);
                Champ<Moteur>(f, "_moteur").Arreter();
                f.Hide();
            }
        }

        /// <summary>La vraie fenêtre, avec un faux GitHub : à l'ouverture, deux heures après, et sans Internet.</summary>
        public static void Recherche()
        {
            string api = MiseAJour.Api, site = MiseAJour.Site, depot = MiseAJour.Depot, reponse = "{}";
            int demandes = 0;
            var serveur = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            serveur.Start();
            string racine = "http://127.0.0.1:" + ((System.Net.IPEndPoint)serveur.LocalEndpoint).Port + "/";
            new Thread(() =>
            {
                try
                {
                    while (true)
                        using (var c = serveur.AcceptTcpClient())
                        using (var flux = c.GetStream())
                        {
                            var o = new byte[4096];
                            flux.Read(o, 0, o.Length);
                            Interlocked.Increment(ref demandes);
                            Thread.Sleep(150);
                            byte[] corps = System.Text.Encoding.UTF8.GetBytes(reponse);
                            byte[] tete = System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + corps.Length + "\r\nConnection: close\r\n\r\n");
                            flux.Write(tete, 0, tete.Length);
                            flux.Write(corps, 0, corps.Length);
                        }
                }
                catch (Exception)
                {
                    // le serveur est arrêté
                }
            }) { IsBackground = true }.Start();

            Directory.CreateDirectory(Dossiers.Donnees);
            new Reglages { TypePc = 1, Theme = "classique" }.Enregistrer(Dossiers.Reglages);
            try
            {
                MiseAJour.Api = racine + "repos/";
                MiseAJour.Site = racine;
                MiseAJour.Depot = "compte/alize";
                using (var f = new Fenetre(() => new MaterielSimule(true), true, new string[0], new EcranSimule(), null))
                {
                    f.Show();
                    Laisser(1200);
                    typeof(Fenetre).GetField("_demo", Prive).SetValue(f, false); // le reste du temps, la démonstration ne va pas sur Internet
                    var scene = Champ<Scene>(f, "_scene");
                    MethodInfo ouvrir = typeof(Fenetre).GetMethod("ChercherSiBesoin", Prive);
                    Func<string> avis = () => (string)typeof(Scene).GetField("_avis", Prive).GetValue(scene) ?? "";
                    reponse = "{\"tag_name\":\"v" + Alize.Programme.Version + "\",\"assets\":[]}";

                    ouvrir.Invoke(f, new object[] { true });
                    Laisser(700);
                    Programme.Verifier("Fenêtre ouverte : on cherche tout de suite", demandes == 1, demandes.ToString());
                    ouvrir.Invoke(f, new object[] { true });
                    Laisser(400);
                    Programme.Verifier("Rouverte dans l'heure : on ne cherche pas", demandes == 1, demandes.ToString());

                    var derniere = typeof(Fenetre).GetField("_derniereMaj", Prive);
                    derniere.SetValue(f, DateTime.UtcNow.AddHours(-2));
                    ouvrir.Invoke(f, new object[] { true });
                    ouvrir.Invoke(f, new object[] { true });
                    Laisser(900);
                    Programme.Verifier("Rouverte deux heures après : une seule demande, sans message", demandes == 2 && avis() == "", demandes + " " + avis());

                    serveur.Server.Close();
                    MiseAJour.Api = "http://127.0.0.1:1/repos/";
                    DateTime avant = DateTime.UtcNow.AddHours(-2);
                    derniere.SetValue(f, avant);
                    ouvrir.Invoke(f, new object[] { true });
                    Laisser(1500);
                    Programme.Verifier("Sans Internet : pas de message, et on réessaiera", avis() == "" && (DateTime)derniere.GetValue(f) == avant, avis());
                    Champ<Moteur>(f, "_moteur").Arreter();
                    f.Hide();
                }
            }
            finally
            {
                serveur.Stop();
                MiseAJour.Api = api;
                MiseAJour.Site = site;
                MiseAJour.Depot = depot;
            }
        }

        /// <summary>Une version plus récente : l'accueil s'ouvre avec le bouton pour l'installer.</summary>
        public static void Annonce()
        {
            new Reglages { TypePc = 1, Theme = "classique" }.Enregistrer(Dossiers.Reglages);
            using (var f = new Fenetre(() => new MaterielSimule(true), true, new string[0], new EcranSimule(), null))
            {
                f.Show();
                Laisser(1200);
                typeof(Fenetre).GetMethod("Aller", Prive).Invoke(f, new object[] { 3 });
                var scene = Champ<Scene>(f, "_scene");
                var suite = new Action<Sortie, bool>((s, j) => typeof(Fenetre).GetMethod("Ouvrir", Prive).MakeGenericMethod(typeof(PageAccueil)).Invoke(f, null));
                typeof(Fenetre).GetMethod("Annoncer", Prive).Invoke(f, new object[] { new Sortie { Version = "99.1" } });
                suite(null, true);
                Laisser(300);
                Programme.Verifier("Nouvelle version : l'accueil propose de l'installer", scene.PageOuverte is PageAccueil && scene.PageOuverte.Elements.OfType<Bouton>().Any(b => b.Visible && b.Texte == Langue.T("Mettre à jour")));
                Champ<Moteur>(f, "_moteur").Arreter();
                f.Hide();
            }
        }

        /// <summary>Démarrer avec Windows : l'interface n'attend jamais, et le dernier clic gagne toujours.</summary>
        public static void Demarrage()
        {
            Func<bool> lire = DemarrageAuto.Lire;
            Action<bool> ecrire = DemarrageAuto.Ecrire;
            bool tache = true;
            int ensemble = 0, maximum = 0, reponses = 0;
            bool derniere = false;
            Action occuper = () =>
            {
                maximum = Math.Max(maximum, Interlocked.Increment(ref ensemble));
                Thread.Sleep(120);
                Interlocked.Decrement(ref ensemble);
            };
            DemarrageAuto.Lire = () => { occuper(); return tache; };
            DemarrageAuto.Ecrire = v => { occuper(); tache = v; };
            Action<bool> suite = v => { derniere = v; Interlocked.Increment(ref reponses); };
            try
            {
                var montre = System.Diagnostics.Stopwatch.StartNew();
                DemarrageAuto.Demander(suite);
                long attente = montre.ElapsedMilliseconds;
                Programme.Verifier("Démarrer avec Windows : la fenêtre n'attend pas", attente < 60, attente + " ms");
                Attendre(() => reponses == 1);
                Programme.Verifier("Démarrer avec Windows : la réponse arrive", reponses == 1 && derniere && DemarrageAuto.Connu == true);

                foreach (bool v in new[] { false, true, false, true, false }) DemarrageAuto.Regler(v, suite);
                Programme.Verifier("Démarrer avec Windows : le clic compte tout de suite", DemarrageAuto.Connu == false);
                Attendre(() => reponses == 2);
                Thread.Sleep(400);
                Programme.Verifier("Démarrer avec Windows : le dernier clic gagne", !tache && !derniere && reponses == 2 && DemarrageAuto.Connu == false, tache + " " + derniere + " " + reponses);

                DemarrageAuto.Demander(suite); // la page s'ouvre, puis on clique avant la réponse
                Thread.Sleep(40);
                DemarrageAuto.Regler(true, suite);
                Attendre(() => reponses == 3);
                Programme.Verifier("Démarrer avec Windows : un clic pendant la question", tache && derniere && DemarrageAuto.Connu == true);

                DemarrageAuto.Ecrire = v => occuper(); // Windows refuse
                DemarrageAuto.Regler(false, suite);
                Attendre(() => reponses == 4);
                Programme.Verifier("Démarrer avec Windows : un refus se voit", derniere && DemarrageAuto.Connu == true);

                DemarrageAuto.Lire = () => { throw new IOException("essai"); };
                DemarrageAuto.Demander(suite);
                Attendre(() => reponses == 5);
                Programme.Verifier("Démarrer avec Windows : une erreur ne bloque rien", reponses == 5 && !derniere);
                Programme.Verifier("Démarrer avec Windows : une seule demande à la fois", maximum == 1, maximum.ToString());
            }
            finally
            {
                DemarrageAuto.Lire = lire;
                DemarrageAuto.Ecrire = ecrire;
            }
        }

        private static void Attendre(Func<bool> condition)
        {
            DateTime fin = DateTime.UtcNow.AddSeconds(5);
            while (!condition() && DateTime.UtcNow < fin) Thread.Sleep(10);
        }
    }
}
