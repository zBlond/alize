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
            Echelle.Adapter((int)Echelle.LargeurBase);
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
