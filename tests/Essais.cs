using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Reflection;

namespace Alize.Essais
{
    internal static class Programme
    {
        private static int _ok, _ko;

        internal static void Verifier(string quoi, bool condition, string detail = "")
        {
            if (condition) _ok++;
            else
            {
                _ko++;
                Console.WriteLine("ECHEC  " + quoi + (detail.Length > 0 ? "  -> " + detail : ""));
            }
        }

        private static int Main(string[] args)
        {
            if (args.Contains("--plein-ecran"))
            {
                OccuperEcran();
                return 0;
            }

            if (args.Contains("--onglets")) SeulementOnglets = true;
            Dossiers.Donnees = Path.Combine(Path.GetTempPath(), "alize-essais-" + Process.GetCurrentProcess().Id);
            Essai("Courbes", EssaiCourbes);
            Essai("Lissage", EssaiLissage);
            Essai("Choix des capteurs", EssaiChoix);
            Essai("Vérification des ventilos", EssaiVerification);
            Essai("Pilotage", EssaiPilotage);
            Essai("Ventilos de la carte graphique", EssaiGraphique);
            Essai("Réglages", EssaiReglages);
            Essai("Gardien", EssaiGardien);
            Essai("Noms", EssaiNoms);
            Essai("Noms courts", EssaiNomsCourts);
            Essai("Programmes qui travaillent", EssaiProgrammes);
            Essai("Petite fenêtre", EssaiPetite);
            Essai("Comparaison des tests", EssaiComparer);
            Essai("Mode Frais", EssaiFrais);
            Essai("Élément choisi lisible", EssaiTeinte);
            Essai("Un mode par jeu", EssaiParJeu);
            Essai("Nouvelles versions", EssaiMaj);
            Essai("Tâche de démarrage", EssaiTache);
            Essai("Bibliothèques incluses", EssaiBibliotheques);
            Essai("Prise et retour des ventilos", EssaiPrise);
            Essai("Courbe par ventilo", EssaiCourbeParVentilo);
            Essai("Vitesse fixe", EssaiFixe);
            Essai("Historique", EssaiHistorique);
            Essai("Suivi des parties", EssaiParties);
            Essai("Mode jeu et mode nuit", EssaiAutomatisme);
            Essai("Test de refroidissement", EssaiRefroidir);
            Essai("Poussière", EssaiPoussiere);
            Essai("Import des réglages", EssaiImport);
            Essai("Portable", EssaiPortable);
            Essai("Langue", EssaiLangue);
            Essai("Sauvegarde des réglages", EssaiSauvegarde);
            Essai("Zoom de la fenêtre", EssaiEchelle);
            Essai("Vitre", EssaiVitre);
            Essai("Sons", EssaiSons);
            Essai("Courbe de l'historique", EssaiCourbeUnique);
            Essai("Mise en page", MiseEnPage.Essayer);
            Essai("Passages d'un onglet à l'autre", Onglets.Essayer);
            Essai("Démarrer avec Windows", Onglets.Demarrage);
            Essai("Recherche depuis un onglet", Onglets.Recherche);
            Essai("Annonce sur le premier onglet", Onglets.Annonce);
            if (Systeme.Windows) Essai("Fenêtre en plein écran", EssaiPleinEcran);
            if (args.Contains("--moteur")) Essai("Moteur complet", EssaiMoteur);
            try { Directory.Delete(Dossiers.Donnees, true); } catch { }
            Console.WriteLine(_ko == 0 ? "TOUT EST BON : " + _ok + " vérifications" : _ko + " échec(s) sur " + (_ok + _ko));
            return _ko == 0 ? 0 : 1;
        }

        private static bool SeulementOnglets; // --onglets : pour refaire vite ce seul essai

        private static void Essai(string nom, Action a)
        {
            if (SeulementOnglets && !nom.Contains("fixe") && !nom.Contains("onglet") && !nom.Contains("Démarrer")) return;
            int avant = _ko;
            Stopwatch s = Stopwatch.StartNew();
            try { a(); }
            catch (Exception e)
            {
                _ko++;
                Console.WriteLine("ECHEC  " + nom + " a planté : " + e);
            }

            Console.WriteLine((_ko == avant ? "ok     " : "KO     ") + nom + " (" + s.ElapsedMilliseconds + " ms)");
        }

        // ------------------------------------------------------------------

        private static void EssaiCourbes()
        {
            var r = new Reglages();
            foreach (Mode m in new[] { Mode.Silencieux, Mode.Equilibre, Mode.Performance, Mode.Perso })
            {
                float avant = 0;
                for (float t = -20; t <= 130; t += 0.5f)
                {
                    float p = Courbes.Interpoler(Courbes.Pour(m, r), t);
                    Verifier(m + " reste entre le plancher et 100 % à " + t, p >= Courbes.Plancher && p <= 100, p.ToString());
                    Verifier(m + " ne ralentit jamais quand ça chauffe à " + t, p >= avant - 0.001f);
                    avant = p;
                }

                Verifier(m + " est à fond avant l'urgence", Courbes.Interpoler(Courbes.Pour(m, r), Courbes.Urgence) == 100);
            }

            for (float t = 30; t < 85; t++)
            {
                float s = Courbes.Interpoler(Courbes.Pour(Mode.Silencieux, r), t), e = Courbes.Interpoler(Courbes.Pour(Mode.Equilibre, r), t), p = Courbes.Interpoler(Courbes.Pour(Mode.Performance, r), t);
                Verifier("Silencieux <= Équilibré <= Performance à " + t, s <= e && e <= p, s + " " + e + " " + p);
            }

            // Courbes perso abîmées ou absurdes : toujours rendues sûres.
            var h = new Random(3);
            for (int i = 0; i < 3000; i++)
            {
                var brut = new List<PointCourbe>();
                int n = h.Next(0, 9);
                for (int k = 0; k < n; k++)
                    brut.Add(h.Next(12) == 0 ? null : new PointCourbe(
                        h.Next(15) == 0 ? float.NaN : (float)(h.NextDouble() * 400 - 150),
                        h.Next(15) == 0 ? float.PositiveInfinity : (float)(h.NextDouble() * 400 - 150)));
                List<PointCourbe> c = Courbes.Assainir(brut);
                bool bon = c.Count == 5 && c.All(x => x.P >= Courbes.Plancher && x.P <= 100 && x.T >= 25 && x.T <= 88) && c[4].P == 100;
                for (int k = 1; k < c.Count; k++) bon &= c[k].T >= c[k - 1].T && c[k].P >= c[k - 1].P;
                Verifier("Courbe assainie " + i, bon, string.Join(" ", c.Select(x => x.T + ":" + x.P).ToArray()));
                for (float t = 0; t < 110; t += 7) Verifier("Interpolation sûre " + i, Courbes.Interpoler(c, t) >= Courbes.Plancher && Courbes.Interpoler(c, t) <= 100);
            }
        }

        private static void EssaiLissage()
        {
            IList<PointCourbe> c = Courbes.Pour(Mode.Silencieux, new Reglages());
            var r = new Regulateur();
            float p = 0;
            for (int i = 0; i < 20; i++) p = r.Suivant(45, c, 30, 1);
            Verifier("Au repos, Silencieux est au plancher", Math.Abs(p - 30) < 0.5f, p.ToString());

            float pic = r.Suivant(78, c, 30, 1);
            Verifier("Un pic d'une seconde ne fait pas hurler les ventilos", pic < 45, pic.ToString());
            for (int i = 0; i < 12; i++) p = r.Suivant(78, c, 30, 1);
            Verifier("Une vraie chauffe est suivie en 12 s", p > 65, p.ToString());

            Verifier("90° : à fond tout de suite", new Regulateur().Suivant(90, c, 30, 1) == 100);
            Verifier("Urgence pendant un cycle", r.Suivant(93, c, 30, 1) == 100);
            float apres = r.Suivant(50, c, 30, 1);
            Verifier("La descente est douce", apres >= 95, apres.ToString());
            Verifier("La vitesse minimale choisie est respectée", new Regulateur().Suivant(20, c, 50, 1) == 50);
        }

        private static CapteurTemp T(Famille f, string nom, float? v, int rang = 0, string id = null)
        {
            return new CapteurTemp { Famille = f, Nom = nom, Valeur = v, Rang = rang, Id = id ?? nom, Materiel = "x" };
        }

        private static void EssaiChoix()
        {
            var intel = new[] { T(Famille.Processeur, "CPU Core #1", 60), T(Famille.Processeur, "Core Max", 66), T(Famille.Processeur, "CPU Package", 64) };
            Verifier("Intel : CPU Package", Choix.Processeur(intel).Nom == "CPU Package");
            var amd = new[] { T(Famille.Processeur, "CCD1 (Tdie)", 71), T(Famille.Processeur, "Core (Tctl/Tdie)", 69) };
            Verifier("AMD : Tctl/Tdie", Choix.Processeur(amd).Nom == "Core (Tctl/Tdie)");
            Verifier("Valeur absurde ignorée", Choix.Processeur(new[] { T(Famille.Processeur, "CPU Package", 0), T(Famille.Processeur, "CPU Core #1", 51) }).Nom == "CPU Core #1");
            Verifier("Aucun capteur", Choix.Processeur(new CapteurTemp[0]) == null);
            Verifier("« Distance to TjMax » n'est pas une température", !Choix.EstVraieTemperature("CPU Core #1 Distance to TjMax"));
            Verifier("Seuils du disque ignorés", !Choix.EstVraieTemperature("Warning Temperature") && !Choix.EstVraieTemperature("Critical Temperature") && Choix.EstVraieTemperature("Composite Temperature"));
            Verifier("Vraie carte graphique avant celle du processeur",
                Choix.CarteGraphique(new[] { T(Famille.CarteGraphique, "GPU Core", 50, 2, "intel"), T(Famille.CarteGraphique, "GPU Core", 44, 0, "nvidia") }).Id == "nvidia");
            var gigabyte = new[] { T(Famille.CarteMere, "Temperature #1", 33), T(Famille.CarteMere, "Temperature #6", -55) };
            Verifier("Carte inconnue : premier capteur plausible", Choix.CarteMere(gigabyte, "").Nom == "Temperature #1");
            var connue = new[] { T(Famille.CarteMere, "CPU", 60), T(Famille.CarteMere, "VRM MOS", 48), T(Famille.CarteMere, "System #1", 36) };
            Verifier("Carte connue : System", Choix.CarteMere(connue, "").Nom == "System #1");
            Verifier("Le choix de l'utilisateur gagne", Choix.CarteMere(connue, "VRM MOS").Nom == "VRM MOS");
            Verifier("Disque le plus chaud", Choix.Stockage(new[] { T(Famille.Stockage, "Temperature", 33), T(Famille.Stockage, "Composite Temperature", 47) }).Valeur == 47);
        }

        private static ResultatVerification Lancer(MaterielSimule m, Func<int, bool> continuer = null)
        {
            m.Ouvrir();
            for (int i = 0; i < 30; i++) m.Avancer(1);
            m.Lire();
            int secondes = 0;
            var v = new Verification(m, s =>
            {
                m.Avancer(s);
                secondes++;
                return continuer == null || continuer(secondes);
            }, a => { });
            return v.Lancer();
        }

        private static bool ToutAuBios(MaterielSimule m)
        {
            return Enumerable.Range(0, m.Sorties.Count).All(i => m.Commande(i) == null);
        }

        private static void EssaiVerification()
        {
            var m = new MaterielSimule(false);
            ResultatVerification r = Lancer(m);
            Verifier("H410M : terminée", r.Terminee, r.Arret);
            Verifier("H410M : 2 ventilos sur 6 prises", r.Ventilos.Count == 2 && r.Ventilos.All(v => v.Repond), r.Ventilos.Count.ToString());
            Verifier("H410M : bonnes paires", r.Ventilos.All(v => v.Id.EndsWith("control/" + v.IdTours.Substring(v.IdTours.LastIndexOf('/') + 1))), string.Join(" ", r.Ventilos.Select(v => v.Id + "=" + v.IdTours).ToArray()));
            Verifier("Aucun ventilo sous 45 % pendant l'essai", m.PlusPetiteCommande >= Verification.VitesseEssai, m.PlusPetiteCommande.ToString());
            Verifier("Tout revient au BIOS", ToutAuBios(m));

            // Prises et compteurs mélangés, comme sur certaines cartes.
            m = new MaterielSimule(false);
            m.Ventilos.Clear();
            m.Ventilos.Add(new MaterielSimule.VentiloSimule { Sortie = 3, ToursMax = 2100, Tours = 900 });
            m.Ventilos.Add(new MaterielSimule.VentiloSimule { Sortie = 0, ToursMax = 1300, Tours = 600 });
            m.Ventilos.Add(new MaterielSimule.VentiloSimule { Sortie = 5, ToursMax = 1500, Tours = 700 });
            r = Lancer(m);
            var paires = r.Ventilos.Where(v => v.Repond).ToDictionary(v => v.IdTours.Last(), v => v.Id.Last());
            Verifier("Prises mélangées retrouvées", paires.Count == 3 && paires['0'] == '3' && paires['1'] == '0' && paires['2'] == '5', string.Join(" ", paires.Select(p => p.Key + ">" + p.Value).ToArray()));

            // Un ventilo 3 broches qui tourne toujours à fond.
            m = new MaterielSimule(false);
            m.Ventilos[1].Sortie = -1;
            r = Lancer(m);
            Verifier("Ventilo muet signalé", r.Terminee && r.Ventilos.Count(v => v.Repond) == 1 && r.Ventilos.Count(v => !v.Repond) == 1);

            // Rien ne tourne.
            m = new MaterielSimule(false);
            m.Ventilos.Clear();
            r = Lancer(m);
            Verifier("Aucun ventilo : terminé sans erreur", r.Terminee && r.Ventilos.Count == 0 && ToutAuBios(m));

            // Arrêt demandé au milieu.
            m = new MaterielSimule(false);
            r = Lancer(m, s => s < 11);
            Verifier("Arrêt demandé : tout revient au BIOS", !r.Terminee && r.Arret != null && ToutAuBios(m));

            // Processeur trop chaud.
            m = new MaterielSimule(false) { CpuForce = 88 };
            r = Lancer(m);
            Verifier("Trop chaud : on n'essaie pas", !r.Terminee && ToutAuBios(m));

            // Panne en plein essai.
            m = new MaterielSimule(false);
            bool leve = false;
            try { Lancer(m, s => { if (s == 12) throw new InvalidOperationException("panne"); return true; }); }
            catch (InvalidOperationException) { leve = true; }
            Verifier("Panne en plein essai : tout revient au BIOS", leve && ToutAuBios(m));
        }

        private static Reglages Prets(MaterielSimule m, Mode mode)
        {
            ResultatVerification v = Lancer(m);
            var r = new Reglages { Mode = (int)mode, Ventilos = v.Ventilos, CarteVerifiee = "x" };
            r.Assainir();
            m.PlusPetiteCommande = 100;
            m.Ecritures.Clear();
            return r;
        }

        private static void Tourner(MaterielSimule m, Pilotage p, Reglages r, int secondes)
        {
            for (int i = 0; i < secondes; i++)
            {
                m.Avancer(1);
                m.Lire();
                p.Tour(r, 1);
            }
        }

        private static void EssaiPilotage()
        {
            // Chaque mode refroidit, et Performance refroidit mieux que Silencieux.
            var fin = new Dictionary<Mode, float>();
            foreach (Mode mode in new[] { Mode.Silencieux, Mode.Equilibre, Mode.Performance, Mode.Perso })
            {
                var m = new MaterielSimule(false) { ChaleurCpu = 0.55f };
                Reglages r = Prets(m, mode);
                var p = new Pilotage(m);
                Tourner(m, p, r, 400);
                fin[mode] = m.Cpu;
                Verifier(mode + " tient deux ventilos", p.SortiesTenues.Count() == 2);
                Verifier(mode + " ne descend pas sous le plancher", m.PlusPetiteCommande >= Courbes.Plancher, m.PlusPetiteCommande.ToString());
                Verifier(mode + " reste sous 85°", m.Cpu < 85, m.Cpu.ToString());
                Verifier(mode + " : pas d'alerte", p.Avertissement == null, p.Avertissement);
                Verifier(mode + " : les prises vides ne sont pas touchées", Enumerable.Range(2, 4).All(i => m.Commande(i) == null));
                int avant = m.Ecritures.Count;
                Tourner(m, p, r, 120);
                Verifier(mode + " : stable, peu d'écritures", m.Ecritures.Count - avant < 24, (m.Ecritures.Count - avant).ToString());
                float bas = 100, haut = 0;
                for (int i = 0; i < 300; i++)
                {
                    Tourner(m, p, r, 1);
                    bas = Math.Min(bas, m.Commande(0) ?? 0);
                    haut = Math.Max(haut, m.Commande(0) ?? 0);
                }

                Verifier(mode + " : pas de yoyo à charge constante", haut - bas <= 6, bas + " à " + haut);

                r.Mode = (int)Mode.Bios;
                Tourner(m, p, r, 1);
                Verifier("Retour au BIOS depuis " + mode, ToutAuBios(m) && !p.Actif);
            }

            Verifier("Performance refroidit mieux que Silencieux", fin[Mode.Performance] < fin[Mode.Silencieux] - 1, fin[Mode.Performance] + " / " + fin[Mode.Silencieux]);

            // Urgence.
            {
                var m = new MaterielSimule(false);
                Reglages r = Prets(m, Mode.Silencieux);
                var p = new Pilotage(m);
                Tourner(m, p, r, 20);
                m.CpuForce = 92;
                Tourner(m, p, r, 1);
                Verifier("92° : tous les ventilos à fond en une seconde", m.Commande(0) == 100 && m.Commande(1) == 100, m.Commande(0) + " " + m.Commande(1));
            }

            // Plus de température du processeur.
            {
                var m = new MaterielSimule(false);
                Reglages r = Prets(m, Mode.Silencieux);
                var p = new Pilotage(m);
                Tourner(m, p, r, 20);
                m.SansCpu = true;
                Tourner(m, p, r, 6);
                Verifier("Capteur perdu : le BIOS reprend la main", ToutAuBios(m) && p.Avertissement != null);
                m.SansCpu = false;
                Tourner(m, p, r, 3);
                Verifier("Capteur revenu : Alizé reprend", m.Commande(0) != null && p.Avertissement == null);
            }

            // Ventilo bloqué.
            {
                var m = new MaterielSimule(false);
                Reglages r = Prets(m, Mode.Equilibre);
                var p = new Pilotage(m);
                Tourner(m, p, r, 20);
                m.Ventilos[1].Bloque = true;
                Tourner(m, p, r, 25);
                Verifier("Ventilo arrêté : poussé à fond et signalé", m.Commande(1) == 100 && p.Avertissement != null && p.Avertissement.Contains("ne tourne plus"), p.Avertissement);
            }

            // Un autre logiciel se bat avec nous.
            {
                var m = new MaterielSimule(false);
                Reglages r = Prets(m, Mode.Equilibre);
                var p = new Pilotage(m);
                Tourner(m, p, r, 10);
                m.Intrus = true;
                Tourner(m, p, r, 20);
                Verifier("Conflit repéré", p.Avertissement != null && p.Avertissement.Contains("autre logiciel"), p.Avertissement);
            }

            // Un ventilo que l'utilisateur ne veut pas confier à Alizé.
            {
                var m = new MaterielSimule(false);
                Reglages r = Prets(m, Mode.Equilibre);
                r.Ventilos[0].Gere = false;
                var p = new Pilotage(m);
                Tourner(m, p, r, 10);
                Verifier("Ventilo non géré laissé au BIOS", p.SortiesTenues.Count() == 1 && p.Applique(r.Ventilos[0].Id) == null);
            }

            // Source : la carte graphique chauffe seule.
            {
                var m = new MaterielSimule(false);
                Reglages r = Prets(m, Mode.Equilibre);
                r.Ventilos[0].Source = (int)Source.Processeur;
                r.Ventilos[1].Source = (int)Source.CarteGraphique;
                m.CpuForce = 40;
                var p = new Pilotage(m);
                for (int i = 0; i < 60; i++)
                {
                    m.Avancer(1);
                    m.Gpu = 80;
                    m.Lire();
                    p.Tour(r, 1);
                }

                Verifier("Chaque ventilo suit sa source", m.Commande(1) > 85 && m.Commande(0) < 50, m.Commande(0) + " " + m.Commande(1));
            }
        }

        private static void TournerCarte(MaterielSimule m, PilotageGraphique p, int vitesse, int secondes)
        {
            for (int s = 0; s < secondes; s++)
            {
                m.Avancer(1);
                m.Lire();
                p.Tour(vitesse, 1);
            }
        }

        private static void EssaiGraphique()
        {
            foreach (int v in new[] { 30, 45, 60, 85, 100 })
            {
                float avant = 0;
                for (float t = 0; t < 115; t += 0.5f)
                {
                    float p = Courbes.Interpoler(Courbes.Graphique(v), t);
                    Verifier("Carte à " + v + " % : jamais plus lente que demandé à " + t, p >= v && p <= 100 && p >= avant - 0.001f, p.ToString());
                    Verifier("Carte à " + v + " % : vite quand ça chauffe à " + t, t < 70 || p >= 60, p.ToString());
                    Verifier("Carte à " + v + " % : à fond à " + t, t < 83 || p == 100, p.ToString());
                    avant = p;
                }
            }

            Verifier("Une vitesse absurde reste sûre", Courbes.Graphique(0)[0].P == 30 && Courbes.Graphique(500)[0].P == 100);

            var m = new MaterielSimule(false);
            var g = new PilotageGraphique(m);
            TournerCarte(m, g, 0, 20);
            Verifier("Au départ, la carte décide", !g.Actif && m.Ecritures.Count == 0 && m.ToursGraphique == 0);
            TournerCarte(m, g, 30, 20);
            Verifier("Toujours en marche : ils tournent au repos", g.Actif && m.CommandeGraphique == 30 && m.ToursGraphique > 800 && !g.Refuse, m.CommandeGraphique + " " + m.ToursGraphique);
            Verifier("Un seul ordre quand rien ne change", m.Ecritures.Count(e => e == "carte=30") == 1, string.Join(" ", m.Ecritures.ToArray()));
            TournerCarte(m, g, 60, 15);
            Verifier("Vitesse choisie", m.CommandeGraphique == 60);
            TournerCarte(m, g, 30, 30);
            m.Joue = true;
            TournerCarte(m, g, 30, 90);
            Verifier("En jeu, ils accélèrent", m.CommandeGraphique > 45, m.Gpu + " " + m.CommandeGraphique);
            m.Gpu = 95;
            m.Lire();
            g.Tour(30, 1);
            Verifier("Carte brûlante : à fond tout de suite", m.CommandeGraphique == 100);
            m.Joue = false;
            m.Gpu = 42;
            TournerCarte(m, g, 30, 120);
            Verifier("Après le jeu, retour à la vitesse choisie", m.CommandeGraphique == 30, m.CommandeGraphique.ToString());

            // Le pilote ou un autre logiciel les arrête : l'ordre est répété, et ça repart.
            m.CommandeGraphique = null;
            TournerCarte(m, g, 30, 25);
            Verifier("Arrêtés par un autre : relancés", m.CommandeGraphique == 30 && !g.Refuse && m.ToursGraphique > 800);

            m.SansGpu = true;
            TournerCarte(m, g, 30, 3);
            Verifier("Température illisible un instant : on ne change rien", m.CommandeGraphique == 30);
            TournerCarte(m, g, 30, 4);
            Verifier("Température illisible : la carte reprend la main", m.CommandeGraphique == null && !g.Actif);
            m.SansGpu = false;
            TournerCarte(m, g, 30, 3);
            Verifier("Température revenue : Alizé reprend", m.CommandeGraphique == 30);
            TournerCarte(m, g, 0, 1);
            Verifier("Coupé : la carte reprend la main tout de suite", m.CommandeGraphique == null && !g.Actif);

            var sourd = new MaterielSimule(false) { GraphiqueSourd = true };
            g = new PilotageGraphique(sourd);
            TournerCarte(sourd, g, 30, 40);
            Verifier("Ils ne démarrent pas : on rend la main et on le dit", g.Refuse && !g.Actif && sourd.CommandeGraphique == null && sourd.Ecritures.Count(e => e == "carte=30") == 4, string.Join(" ", sourd.Ecritures.ToArray()));
            int ecritures = sourd.Ecritures.Count;
            TournerCarte(sourd, g, 30, 60);
            Verifier("Puis on n'insiste plus", sourd.Ecritures.Count == ecritures);
            sourd.GraphiqueSourd = false;
            TournerCarte(sourd, g, 45, 20);
            Verifier("Nouvelle vitesse : nouvel essai", !g.Refuse && sourd.CommandeGraphique == 45 && sourd.ToursGraphique > 800);

            var coince = new MaterielSimule(false) { GraphiqueCoince = 30 };
            g = new PilotageGraphique(coince);
            TournerCarte(coince, g, 30, 60);
            Verifier("Coincés à 30 %, au repos : rien ne se voit, tout va bien", g.Actif && !g.Refuse);
            coince.Joue = true;
            TournerCarte(coince, g, 30, 240);
            Verifier("Coincés à 30 % en jeu : la carte reprend la main avant de chauffer", g.Refuse && coince.CommandeGraphique == null, coince.Gpu + " " + coince.CommandeGraphique);

            var sans = new MaterielSimule(false) { SansReglageGraphique = true };
            g = new PilotageGraphique(sans);
            TournerCarte(sans, g, 30, 40);
            Verifier("Carte qui ne se règle pas : on n'écrit rien", sans.Ecritures.Count == 0 && !g.Refuse && !g.Actif);

            var neuf = new Reglages();
            Verifier("Coupé tant qu'on ne le demande pas", !neuf.GraphiqueEnMarche && neuf.VitesseGraphique == 30);
            neuf.VitesseGraphique = 5;
            neuf.Assainir();
            Verifier("Vitesse du fichier remise dans les clous", neuf.VitesseGraphique == 30);
            string f = Path.Combine(Dossiers.Donnees, "carte.json");
            Directory.CreateDirectory(Dossiers.Donnees);
            File.WriteAllText(f, "{\"Mode\":2}");
            Reglages ancien = Reglages.Lire(f);
            Verifier("Réglages d'avant la 0.6.6 : la carte garde la main", !ancien.GraphiqueEnMarche && ancien.VitesseGraphique == 30);
            ancien.GraphiqueEnMarche = true;
            ancien.VitesseGraphique = 55;
            ancien.Enregistrer(f);
            Reglages relu = Reglages.Lire(f);
            Verifier("Choix gardé d'une fois sur l'autre", relu.GraphiqueEnMarche && relu.VitesseGraphique == 55);
        }

        private static void EssaiReglages()
        {
            string f = Path.Combine(Dossiers.Donnees, "r.json");
            var r = new Reglages { Mode = (int)Mode.Perso, SeuilAlerte = 77, VitesseMini = 45, Theme = "clair", ResterPresHorloge = false, Alerte = false };
            r.Ventilos.Add(new ReglageVentilo { Id = "a/control/0", IdTours = "a/fan/0", Nom = "Ventirad été « Arctic »", Source = 1, Repond = true, ToursMax = 1800 });
            r.CourbePerso[2].P = 71;
            r.Enregistrer(f);
            Reglages l = Reglages.Lire(f);
            Verifier("Aller-retour des réglages", l.Mode == 4 && l.SeuilAlerte == 77 && l.VitesseMini == 45 && l.Theme == "transparent" && !l.ResterPresHorloge && !l.Alerte
                                                   && l.Ventilos.Count == 1 && l.Ventilos[0].Nom == "Ventirad été « Arctic »" && l.Ventilos[0].Gere && l.CourbePerso[2].P == 71);
            Verifier("Fichier absent", Reglages.Lire(f + "x").Mode == 0);
            foreach (string mauvais in new[] { "", "{", "null", "[]", "{\"Mode\":99,\"VitesseMini\":-50,\"SeuilAlerte\":9999,\"Theme\":\"rose\",\"Ventilos\":[null,{\"Id\":null},{\"Id\":\"z\",\"Source\":42,\"ToursMax\":-3}],\"CourbePerso\":[{\"T\":10,\"P\":0}]}", "pas du json" })
            {
                File.WriteAllText(f, mauvais);
                l = Reglages.Lire(f);
                Verifier("Fichier abîmé : " + mauvais, l.Mode == 0 && l.VitesseMini == 30 && l.SeuilAlerte >= 60 && l.SeuilAlerte <= 100 && l.Theme == "transparent" && l.CourbePerso.Count == 5
                                                      && l.CourbePerso.All(p => p.P >= 30) && l.Ventilos.All(v => v.Source == 0 && v.ToursMax == 0));
            }

            File.WriteAllText(f, "{\"Mode\":1}");
            l = Reglages.Lire(f);
            Verifier("Ancien fichier incomplet : valeurs par défaut", l.Mode == 1 && l.ResterPresHorloge && l.Alerte && l.SeuilAlerte == 85 && l.VitesseMini == 30
                                                                      && l.Couleur == 3 && !l.ModeJeu && l.ModeEnJeu == 3 && !l.ModeNuit && l.NuitDebut == 22 && l.NuitFin == 7 && !l.AffichageJeu && l.CoinAffichage == 1);
            Reglages copie = r.Copie();
            copie.Ventilos[0].Nom = "autre";
            copie.CourbePerso[2].P = 50;
            Verifier("La copie est indépendante", r.Ventilos[0].Nom != "autre" && r.CourbePerso[2].P == 71);
        }

        private static void EssaiGardien()
        {
            Process p = Process.Start(Systeme.Windows ? new ProcessStartInfo("cmd.exe", "/c exit") { UseShellExecute = false } : new ProcessStartInfo("true") { UseShellExecute = false });
            int pid = p.Id;
            p.WaitForExit();

            string message = null;
            var m = new MaterielSimule(false);
            Session.Effacer();
            Gardien.Monter(pid, () => m, () => m, t => message = t);
            Verifier("Fermeture propre : le gardien ne fait rien", message == null && m.Ecritures.Count == 0);

            Directory.CreateDirectory(Dossiers.Donnees);
            File.WriteAllLines(Dossiers.Session, new[] { pid.ToString(), "/lpc/it8689e/0/control/0", "/lpc/it8689e/0/control/1" });
            Gardien.Monter(pid, () => m, () => m, t => message = t);
            Verifier("Plantage : ventilos à fond et message", message != null && m.Commande(0) == 100 && m.Commande(1) == 100 && m.Commande(2) == null);
            Verifier("Plantage noté jusqu'au redémarrage", Session.PlantageDepuisDemarrage());
            Verifier("Trace effacée après coup", Session.Lire(pid) == null);

            message = null;
            File.WriteAllLines(Dossiers.Session, new[] { (pid + 1).ToString(), "/lpc/it8689e/0/control/0" });
            Gardien.Monter(pid, () => m, () => m, t => message = t);
            Verifier("Trace d'un autre processus : ignorée", message == null);

            // Carte graphique : rendue à elle-même, jamais mise à fond, et sans message.
            File.Delete(Path.Combine(Dossiers.Donnees, "plantage.txt"));
            var g = new MaterielSimule(false) { CommandeGraphique = 40 };
            File.WriteAllLines(Dossiers.Session, new[] { pid.ToString(), "/gpu-nvidia/0/control/1" });
            Gardien.Monter(pid, () => { throw new InvalidOperationException("la carte mère n'a pas à être ouverte"); }, () => g, t => message = t);
            Verifier("Plantage, carte graphique seule : la carte reprend la main", message == null && g.CommandeGraphique == null && g.Ecritures.SequenceEqual(new[] { "carte=auto" }) && Session.Lire(pid) == null && !Session.PlantageDepuisDemarrage());
            g = new MaterielSimule(false) { CommandeGraphique = 40 };
            File.WriteAllLines(Dossiers.Session, new[] { pid.ToString(), "/gpu-nvidia/0/control/1", "/lpc/it8689e/0/control/1" });
            Gardien.Monter(pid, () => g, () => { throw new InvalidOperationException("pilote de la carte en panne"); }, t => message = t);
            Verifier("Plantage, carte graphique illisible : les autres passent quand même à fond", message != null && g.Commande(1) == 100 && Session.Lire(pid) == null);
            File.Delete(Path.Combine(Dossiers.Donnees, "plantage.txt"));
            Session.Effacer();
        }

        private static void EssaiNoms()
        {
            Verifier("CPU Fan", Francais.NomVentilo("CPU Fan") == "Ventirad du processeur");
            Verifier("System Fan #2", Francais.NomVentilo("System Fan #2") == "Ventilo boîtier 2");
            Verifier("System Fan #3 / Pump", Francais.NomVentilo("System Fan #3 / Pump") == "Ventilo boîtier 3 ou pompe");
            Verifier("Fan #1", Francais.NomVentilo("Fan #1") == "Ventilo 1");
            Verifier("CPU Optional Fan", Francais.NomVentilo("CPU Optional Fan") == "Processeur, 2e prise");
            Verifier("Vide", Francais.NomVentilo(null) == "Ventilo");
            Verifier("Degrés", Francais.Degres(46.6f) == "47°" && Francais.Degres(null) == "–");
        }

        private static void EssaiTache()
        {
            var x = new System.Xml.XmlDocument();
            x.LoadXml(Installation.Tache("S-1-5-21-1").Substring(Installation.Tache("S-1-5-21-1").IndexOf("<Task", StringComparison.Ordinal)));
            Verifier("Tâche lisible", x.DocumentElement != null && x.InnerXml.Contains("PT0S") && x.InnerXml.Contains("--reduit") && x.InnerXml.Contains("HighestAvailable"));
        }

        private static void EssaiBibliotheques()
        {
            MethodInfo resoudre = typeof(Alize.Programme).GetMethod("Resoudre", BindingFlags.NonPublic | BindingFlags.Static);
            string dossier = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            Verifier("Aucune bibliothèque à côté de l'exe", Directory.GetFiles(dossier, "*.dll").Length == 0);
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) => (Assembly)resoudre.Invoke(null, new object[] { s, e });
            foreach (string b in new[] { "LibreHardwareMonitorLib", "BlackSharp.Core", "DiskInfoToolkit", "HidSharp", "RAMSPDToolkit-NDD", "System.Runtime.CompilerServices.Unsafe" })
            {
                Assembly a = Assembly.Load(b);
                Verifier(b + " se charge depuis l'exe", a != null && a.GetTypes().Length > 0);
                foreach (AssemblyName n in a.GetReferencedAssemblies())
                {
                    bool trouve;
                    try { trouve = Assembly.Load(n) != null; }
                    catch { trouve = false; }
                    Verifier(b + " trouve " + n.Name, trouve);
                }
            }

            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("PawnIO_setup.exe"))
            using (var h = System.Security.Cryptography.SHA256.Create())
                Verifier("Installateur PawnIO intact", BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant() == "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032");
        }

        /// <summary>
        /// Notre code branché sur la vraie classe de réglage de LibreHardwareMonitor,
        /// avec une fausse puce qui note tout ce qu'on lui écrit.
        /// </summary>
        private static void EssaiPrise()
        {
            var ecrits = new List<string>();
            var lecteur = new LecteurLhm();
            var prudents = (LibreHardwareMonitor.Hardware.ISettings)Activator.CreateInstance(typeof(LecteurLhm).GetNestedType("ReglagesPrudents", BindingFlags.NonPublic), true);
            var capteur = new FauxCapteur();
            Type type = typeof(LibreHardwareMonitor.Hardware.Computer).Assembly.GetType("LibreHardwareMonitor.Hardware.Control");
            const BindingFlags tout = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object controle = type.GetConstructors(tout)[0].Invoke(new object[] { capteur, prudents, 0f, 100f });
            capteur.Control = (LibreHardwareMonitor.Hardware.IControl)controle;
            var puce = new FaussePuce { Ecrits = ecrits };
            foreach (KeyValuePair<string, string> e in new Dictionary<string, string> { { "ControlModeChanged", "Mode" }, { "SoftwareControlValueChanged", "Valeur" } })
            {
                EventInfo ev = type.GetEvent(e.Key, tout);
                ev.GetAddMethod(true).Invoke(controle, new object[] { Delegate.CreateDelegate(ev.EventHandlerType, puce, typeof(FaussePuce).GetMethod(e.Value)) });
            }

            var reglables = (Dictionary<string, LibreHardwareMonitor.Hardware.ISensor>)typeof(LecteurLhm).GetField("_reglables", tout).GetValue(lecteur);
            reglables["x"] = capteur;

            lecteur.RendreAuBios("x");
            Verifier("Jamais pris : rien n'est écrit", ecrits.Count == 0, string.Join(" ", ecrits.ToArray()));
            lecteur.Regler("x", 45);
            Verifier("Première prise : 100 % avant la vraie valeur, jamais 0", string.Join(" ", ecrits.ToArray()) == "100 45", string.Join(" ", ecrits.ToArray()));
            ecrits.Clear();
            lecteur.Regler("x", 45);
            Verifier("Réécriture forcée quand on insiste", ecrits.Count == 1, string.Join(" ", ecrits.ToArray()));
            ecrits.Clear();
            lecteur.Regler("x", 5);
            Verifier("Jamais sous le plancher, même si on le demande", string.Join(" ", ecrits.ToArray()) == "30", string.Join(" ", ecrits.ToArray()));
            ecrits.Clear();
            lecteur.RendreAuBios("x");
            Verifier("Retour au BIOS demandé deux fois", string.Join(" ", ecrits.ToArray()) == "bios 30 bios", string.Join(" ", ecrits.ToArray()));
            ecrits.Clear();
            lecteur.Regler("x", 60);
            Verifier("Reprise sans passer par 0", ecrits.All(e => e != "0") && ecrits.Last() == "60", string.Join(" ", ecrits.ToArray()));
            lecteur.Regler("inconnu", 60);
            lecteur.RendreAuBios("inconnu");
        }

        private sealed class FaussePuce
        {
            public List<string> Ecrits;

            public void Mode(LibreHardwareMonitor.Hardware.IControl c)
            {
                if (c.ControlMode == LibreHardwareMonitor.Hardware.ControlMode.Default) Ecrits.Add("bios");
                else if (c.ControlMode == LibreHardwareMonitor.Hardware.ControlMode.Software) Ecrits.Add(Math.Floor(c.SoftwareValue).ToString());
            }

            public void Valeur(LibreHardwareMonitor.Hardware.IControl c)
            {
                if (c.ControlMode == LibreHardwareMonitor.Hardware.ControlMode.Software) Ecrits.Add(Math.Floor(c.SoftwareValue).ToString());
            }
        }

        private sealed class FauxCapteur : LibreHardwareMonitor.Hardware.ISensor
        {
            public LibreHardwareMonitor.Hardware.IControl Control { get; set; }
            public LibreHardwareMonitor.Hardware.IHardware Hardware { get { return null; } }
            public LibreHardwareMonitor.Hardware.Identifier Identifier { get { return new LibreHardwareMonitor.Hardware.Identifier("lpc", "it8689e", "0", "control", "0"); } }
            public int Index { get { return 0; } }
            public bool IsDefaultHidden { get { return false; } }
            public float? Max { get { return null; } }
            public float? Min { get { return null; } }
            public string Name { get { return "Fan #1"; } set { } }
            public IReadOnlyList<LibreHardwareMonitor.Hardware.IParameter> Parameters { get { return new LibreHardwareMonitor.Hardware.IParameter[0]; } }
            public LibreHardwareMonitor.Hardware.SensorType SensorType { get { return LibreHardwareMonitor.Hardware.SensorType.Control; } }
            public float? Value { get { return null; } }
            public IEnumerable<LibreHardwareMonitor.Hardware.SensorValue> Values { get { return new LibreHardwareMonitor.Hardware.SensorValue[0]; } }
            public TimeSpan ValuesTimeWindow { get; set; }
            public void ResetMin() { }
            public void ResetMax() { }
            public void ClearValues() { }
            public void Accept(LibreHardwareMonitor.Hardware.IVisitor visitor) { }
            public void Traverse(LibreHardwareMonitor.Hardware.IVisitor visitor) { }
        }

        // ------------------------------------------------------------------
        // Nouveautés de la 0.2
        // ------------------------------------------------------------------

        private static void EssaiCourbeParVentilo()
        {
            var m = new MaterielSimule(false);
            Reglages r = Prets(m, Mode.Perso);
            r.Ventilos[0].CourbeAPart = true;
            r.Ventilos[0].Courbe = Courbes.Assainir(new[] { new PointCourbe(30, 90), new PointCourbe(40, 92), new PointCourbe(50, 95), new PointCourbe(60, 98), new PointCourbe(70, 100) });
            m.CpuForce = 45;
            var p = new Pilotage(m);
            for (int i = 0; i < 40; i++) { m.Avancer(1); m.Lire(); p.Tour(r, Mode.Perso, 1); }
            Verifier("En Perso, chacun sa courbe", m.Commande(0) > 90 && m.Commande(1) < 55, m.Commande(0) + " " + m.Commande(1));
            for (int i = 0; i < 40; i++) { m.Avancer(1); m.Lire(); p.Tour(r, Mode.Silencieux, 1); }
            Verifier("Dans les autres modes, elle ne sert pas", m.Commande(0) < 40, m.Commande(0) + "");
            r.Ventilos[0].Courbe = null;
            r.Ventilos[0].CourbeAPart = true;
            r.Assainir();
            Verifier("Courbe à part absente : on revient à la commune", !r.Ventilos[0].CourbeAPart);
        }

        private static void EssaiFixe()
        {
            for (int f = 30; f <= 100; f += 5)
            {
                List<PointCourbe> c = Courbes.Fixe(f), propre = Courbes.Assainir(c);
                bool plate = true, monte = true;
                float avant = 0;
                for (float t = 0; t <= 110; t += 0.5f)
                {
                    float p = Courbes.Interpoler(c, t);
                    if (t <= Courbes.FinFixe && Math.Abs(p - f) > 0.01f) plate = false;
                    if (p < avant - 0.01f) monte = false;
                    avant = p;
                }

                Verifier("Vitesse fixe " + f + " % : elle ne bouge pas", plate);
                Verifier("Vitesse fixe " + f + " % : à fond avant l'urgence", monte && Courbes.Interpoler(c, 88) == 100 && Courbes.Interpoler(c, Courbes.Urgence) == 100);
                Verifier("Vitesse fixe " + f + " % : déjà dans les clous", propre.Count == 5 && propre.Zip(c, (x, y) => x.T == y.T && x.P == y.P).All(x => x));
            }

            Verifier("Vitesse fixe : jamais sous 30 %", Courbes.Interpoler(Courbes.Fixe(0), 40) == 30 && Courbes.Interpoler(Courbes.Fixe(-5), 40) == 30);
            Verifier("Première installation : réglage simple", new Reglages().Fixe == 50);

            var m = new MaterielSimule(false);
            Reglages r = Prets(m, Mode.Perso);
            r.Fixe = 50;
            r.VitesseMini = 60; // elle vaut pour les courbes, pas pour une vitesse choisie
            var pil = new Pilotage(m);
            Action<float, int> tourner = (cpu, s) =>
            {
                m.CpuForce = cpu;
                for (int i = 0; i < s; i++) { m.Avancer(1); m.Lire(); pil.Tour(r, Mode.Perso, 1); }
            };
            foreach (float cpu in new[] { 35f, 55f, 70f, 40f })
            {
                tourner(cpu, 60);
                Verifier("Vitesse fixe : 50 % à " + cpu + "°", Math.Abs((m.Commande(0) ?? 0) - 50) <= 1 && Math.Abs((m.Commande(1) ?? 0) - 50) <= 1, m.Commande(0) + " " + m.Commande(1));
            }

            tourner(91, 3);
            Verifier("Vitesse fixe : à fond si ça chauffe trop", m.Commande(0) == 100 && m.Commande(1) == 100, m.Commande(0) + " " + m.Commande(1));
            tourner(45, 90);
            r.Ventilos[0].CourbeAPart = true;
            r.Ventilos[0].Courbe = Courbes.Assainir(null);
            r.Ventilos[0].Fixe = 75;
            tourner(45, 60);
            Verifier("Vitesse fixe : chacun la sienne", Math.Abs((m.Commande(0) ?? 0) - 75) <= 1 && Math.Abs((m.Commande(1) ?? 0) - 50) <= 1, m.Commande(0) + " " + m.Commande(1));
            Verifier("Vitesse fixe : seulement en Perso", Courbes.Pour(Mode.Silencieux, r) != null && Courbes.Interpoler(Courbes.PourVentilo(Mode.Silencieux, r, r.Ventilos[0]), 30) == 30);

            string f1 = Path.Combine(Dossiers.Donnees, "fixe.json");
            r.Enregistrer(f1);
            Reglages l = Reglages.Lire(f1);
            Verifier("Vitesse fixe : gardée", l.Fixe == 50 && l.Ventilos[0].Fixe == 75 && r.Copie().Fixe == 50 && r.Copie().Ventilos[0].Fixe == 75);
            File.WriteAllText(f1, "{\"Mode\":4,\"Fixe\":7,\"Ventilos\":[{\"Id\":\"a\",\"Fixe\":900}]}");
            l = Reglages.Lire(f1);
            Verifier("Vitesse fixe abîmée : remise dans les clous", l.Fixe == 30 && l.Ventilos[0].Fixe == 100);
            File.WriteAllText(f1, "{\"Mode\":4}");
            Verifier("Réglages d'une version d'avant : on suit la courbe", Reglages.Lire(f1).Fixe == 0);
        }

        private static void EssaiHistorique()
        {
            string f = Path.Combine(Dossiers.Donnees, "h.csv");
            var t0 = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
            var h = new Historique(f);
            for (int s = 0; s < 3600 * 3; s++)
            {
                if (s >= 3600 && s < 7200) continue; // PC éteint une heure
                h.Noter(t0.AddSeconds(s), 50 + s / 3600f, 40, s % 2 == 0 ? (float?)30 : null, null, 60);
            }

            h.Clore();
            DateTime fin = t0.AddHours(3);
            Verifier("Une ligne par minute", h.NombrePoints == 120, h.NombrePoints.ToString());
            float?[][] r = h.Resumer(fin, 180, 180);
            Verifier("Autant de colonnes que demandé", r.Length == 5 && r.All(x => x.Length == 180));
            Verifier("Le trou reste un trou", r[0].Skip(62).Take(56).All(v => !v.HasValue) && r[0][10].HasValue && r[0][170].HasValue);
            Verifier("Les moyennes sont justes", Math.Abs(r[0][0].Value - 50) < 0.1f && Math.Abs(r[2][5].Value - 30) < 0.01f && r[3].All(v => !v.HasValue), r[0][0] + "");
            var h2 = new Historique(f);
            h2.Charger(fin);
            Verifier("Relu après un redémarrage", h2.NombrePoints == 120, h2.NombrePoints.ToString());
            float?[][] r2 = h2.Resumer(fin, 180, 180);
            Verifier("Mêmes valeurs après relecture", Enumerable.Range(0, 180).All(i => r[0][i].HasValue == r2[0][i].HasValue && (!r[0][i].HasValue || Math.Abs(r[0][i].Value - r2[0][i].Value) < 0.06f)));
            h2.Charger(fin.AddDays(8));
            Verifier("Au-delà de sept jours, c'est oublié", h2.NombrePoints == 0);

            File.WriteAllText(f, "n'importe quoi\n;;;;\n12;a;b\n" + Historique.MinuteDe(fin) + ";1e9;NaN;;;\n");
            h2.Charger(fin);
            Verifier("Fichier abîmé : pas de plantage, pas de valeur absurde", h2.Resumer(fin.AddMinutes(1), 60, 60).All(x => x.All(v => !v.HasValue)));

            // L'heure du PC recule d'une heure (pile de la carte mère, changement manuel).
            var h3 = new Historique(null);
            for (int s = 0; s < 300; s++) h3.Noter(t0.AddSeconds(s), 50);
            for (int s = 0; s < 300; s++) h3.Noter(t0.AddHours(-1).AddSeconds(s), 50);
            Verifier("Horloge qui recule : les anciennes mesures restent", h3.NombrePoints >= 4 && h3.NombrePoints <= 6, h3.NombrePoints.ToString());
        }

        private static Bilan Jouer(SuiviPartie s, ref DateTime t, int secondes, string ecran, float? charge, float cpu, float gpu, bool lecteur = false)
        {
            Bilan fin = null;
            for (int i = 0; i < secondes; i++)
            {
                t = t.AddSeconds(1);
                fin = s.Tour(t, ecran, lecteur, charge, cpu, gpu, 70, 1) ?? fin;
            }

            return fin;
        }

        private static void EssaiParties()
        {
            var t = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
            var s = new SuiviPartie();
            Jouer(s, ref t, 600, "Film", 25, 45, 40, true);
            Verifier("Un film en plein écran n'est pas un jeu", !s.EnJeu);
            Jouer(s, ref t, 600, "Film", null, 45, 40, true);
            Verifier("Charge inconnue : un lecteur vidéo ne compte pas", !s.EnJeu);
            Jouer(s, ref t, 600, "Diaporama", 4, 45, 40);
            Verifier("Un programme tranquille en plein écran n'est pas un jeu", !s.EnJeu);
            var petit = new SuiviPartie();
            DateTime t2 = t;
            Jouer(petit, ref t2, 45, "Petit jeu", 16, 50, 45);
            Verifier("Un petit jeu à 60 images par seconde est repéré", petit.EnJeu);
            var web = new SuiviPartie();
            Jouer(web, ref t2, 60, "Jeu web", 70, 50, 60, true);
            Verifier("Un jeu dans le navigateur qui charge vraiment est repéré", web.EnJeu);
            var sansCharge = new SuiviPartie();
            Jouer(sansCharge, ref t2, 45, "Jeu", null, 50, 60);
            Verifier("Charge inconnue : un jeu en plein écran compte quand même", sansCharge.EnJeu);
            Jouer(s, ref t, 600, null, 90, 60, 70);
            Verifier("Un calcul sans plein écran n'est pas un jeu", !s.EnJeu);
            Jouer(s, ref t, 45, "Jeu A", 80, 60, 65);
            Verifier("Un jeu est repéré en moins de 45 s", s.EnJeu && s.Nom == "Jeu A");
            Jouer(s, ref t, 600, "Jeu A", 80, 70, 82);
            Verifier("Retour au bureau d'une minute : la partie continue", Jouer(s, ref t, 60, null, 5, 50, 50) == null && s.EnJeu);
            Jouer(s, ref t, 600, "Jeu A", 80, 74, 70);
            Bilan b = Jouer(s, ref t, 120, null, 5, 45, 45);
            Verifier("Fin de partie : un bilan", b != null && !s.EnJeu);
            Verifier("Durée sans l'attente de fin", b != null && Math.Abs(b.Minutes - (45 + 600 + 60 + 600) / 60.0) < 0.6, b == null ? "" : b.Minutes.ToString());
            Verifier("Maximums, moyennes et temps au chaud", b != null && b.CpuMax == 74 && b.GpuMax == 82 && b.CpuMoyen > 70 && b.CpuMoyen < 74 && Math.Abs(b.MinutesChaudes - 10) < 0.2, b == null ? "" : b.CpuMoyen + " " + b.MinutesChaudes);
            Jouer(s, ref t, 100, "Jeu B", 90, 60, 60);
            Verifier("Partie de deux minutes : pas de bilan", Jouer(s, ref t, 120, null, 5, 45, 45) == null && !s.EnJeu);

            var liste = new List<Bilan>();
            for (int i = 0; i < 40; i++) Parties.Ajouter(liste, new Bilan { Nom = "n" + i, Minutes = 10 });
            Verifier("On garde les 30 dernières", liste.Count == 30 && Parties.Lire().Count == 30 && Parties.Lire().Last().Nom == "n39");
            string texte = PageHistorique.Texte(new Bilan { Nom = "Jeu", Minutes = 72, CpuMax = 71.4f, GpuMax = 78, MinutesChaudes = 0, VentilosMoyen = 64 });
            Verifier("Bilan à copier", texte.Contains("1 h 12") && texte.Contains("71°") && texte.Contains("jamais") && !texte.Contains("—"), texte);
            Verifier("Durées en français", Francais.Duree(0.3) == "moins d'une minute" && Francais.Duree(59.6) == "1 h" && Francais.Duree(65) == "1 h 05" && Francais.Duree(12) == "12 min", Francais.Duree(59.6));
        }

        /// <summary>Lancé à part : une fausse fenêtre de jeu, sans bord, qui couvre l'écran quelques secondes.</summary>
        private static void OccuperEcran()
        {
            var f = new System.Windows.Forms.Form
            {
                Text = "Faux jeu", FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual,
                Bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds, TopMost = true, BackColor = System.Drawing.Color.DarkGreen
            };
            var t = new System.Windows.Forms.Timer { Interval = 9000 };
            t.Tick += (s, e) => f.Close();
            t.Start();
            f.Shown += (s, e) => f.Activate();
            System.Windows.Forms.Application.Run(f);
        }

        private static void EssaiPleinEcran()
        {
            var ecran = new EcranWindows();
            bool lecteur;
            Verifier("Rien en plein écran au départ", ecran.PleinEcran(out lecteur) == null);
            using (Process p = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--plein-ecran") { UseShellExecute = false }))
            {
                string vu = null;
                Attendre(() => (vu = ecran.PleinEcran(out lecteur)) != null, 8);
                Verifier("Le faux jeu est vu, avec son nom", vu == "Faux jeu", vu ?? "rien");
                Verifier("Ce n'est pas un lecteur vidéo", !lecteur);
                p.WaitForExit(15000);
            }

            Attendre(() => ecran.PleinEcran(out lecteur) == null, 4);
            Verifier("Fermé : plus rien", ecran.PleinEcran(out lecteur) == null);
        }

        private static void EssaiAutomatisme()
        {
            Verifier("Nuit à cheval sur minuit", Automatisme.EstNuit(23, 22, 7) && Automatisme.EstNuit(3, 22, 7) && !Automatisme.EstNuit(7, 22, 7) && !Automatisme.EstNuit(21, 22, 7));
            Verifier("Nuit après minuit", Automatisme.EstNuit(1, 1, 9) && !Automatisme.EstNuit(0, 1, 9) && !Automatisme.EstNuit(9, 1, 9));
            Verifier("Même heure de début et de fin : jamais", !Automatisme.EstNuit(8, 8, 8));
            var r = new Reglages { Mode = (int)Mode.Equilibre, ModeJeu = true, ModeEnJeu = (int)Mode.Performance, ModeNuit = true };
            Raison pourquoi;
            var nuit = new DateTime(2026, 12, 20, 23, 0, 0);
            var jour = new DateTime(2026, 12, 20, 15, 0, 0);
            Verifier("Le jeu passe avant la nuit", Automatisme.Choisir(r, true, nuit, out pourquoi) == Mode.Performance && pourquoi == Raison.Jeu);
            Verifier("La nuit passe avant le choix", Automatisme.Choisir(r, false, nuit, out pourquoi) == Mode.Silencieux && pourquoi == Raison.Nuit);
            Verifier("Sinon, le choix", Automatisme.Choisir(r, false, jour, out pourquoi) == Mode.Equilibre && pourquoi == Raison.Choisi);
            r.ModeJeu = r.ModeNuit = false;
            Verifier("Tout coupé : toujours le choix", Automatisme.Choisir(r, true, nuit, out pourquoi) == Mode.Equilibre);
        }

        private sealed class FausseCharge : ICharge
        {
            public int Demarrages, Arrets;
            public void Demarrer() { Demarrages++; }
            public void Arreter() { Arrets++; }
        }

        private static EtatEssai Chauffer(Func<int, float?> temperature, out FausseCharge charge)
        {
            charge = new FausseCharge();
            var e = new EssaiRefroidissement(charge, Mode.Equilibre);
            int s = 0;
            while (e.Tour(1, temperature(s)) && s < 1000) s++;
            Verifier("Le test finit toujours", s < 300, s.ToString());
            Verifier("Le processeur est toujours relâché à la fin", charge.Arrets >= 1 && charge.Demarrages <= 1);
            return e.Etat;
        }

        private static void EssaiRefroidir()
        {
            FausseCharge c;
            EtatEssai e = Chauffer(s => s < 15 ? 40 : 66, out c);
            Verifier("Frais : très bon", e.Verdict == Verdict.TresBon && Math.Abs(e.Depart - 40) < 0.1f && e.Max == 66 && c.Demarrages == 1, e.Verdict + " " + e.Depart + " " + e.Max);
            Verifier("79° : bon", Chauffer(s => s < 15 ? 45 : 79, out c).Verdict == Verdict.Bon);
            Verifier("86° : juste", Chauffer(s => s < 15 ? 45 : 86, out c).Verdict == Verdict.Juste);
            e = Chauffer(s => s < 15 ? 50 : Math.Min(98, 50 + (s - 15) * 2), out c);
            Verifier("Trop chaud : arrêt immédiat", e.Verdict == Verdict.TropChaud && e.Max <= 95 && e.Secondes < 30, e.Max + " " + e.Secondes);
            e = Chauffer(s => s == 60 ? 91 : 80, out c);
            Verifier("Un pic d'une seconde n'arrête pas le test", e.Secondes > 150, e.Secondes.ToString());
            Verifier("Température perdue : test interrompu", Chauffer(s => s < 40 ? (float?)60 : null, out c).Verdict == Verdict.Interrompu);
            Verifier("Aucune température : le processeur n'est jamais chargé", Chauffer(s => null, out c).Verdict == Verdict.Interrompu && c.Demarrages == 0);

            // La vraie charge démarre et s'arrête vite.
            var vraie = new ChargeProcesseur();
            Stopwatch h = Stopwatch.StartNew();
            vraie.Demarrer();
            System.Threading.Thread.Sleep(300);
            TimeSpan avant = Process.GetCurrentProcess().TotalProcessorTime;
            System.Threading.Thread.Sleep(400);
            double travail = (Process.GetCurrentProcess().TotalProcessorTime - avant).TotalMilliseconds;
            vraie.Arreter();
            Verifier("Le processeur travaille vraiment", travail > 250, travail.ToString());
            Verifier("Et s'arrête tout de suite", h.ElapsedMilliseconds < 2500, h.ElapsedMilliseconds.ToString());
        }

        private static EtatEssai ChaufferPortable(Func<int, float?> temperature)
        {
            var c = new FausseCharge();
            var e = new EssaiRefroidissement(c, Mode.Bios, true);
            int s = 0;
            while (e.Tour(1, temperature(s)) && s < 1000) s++;
            Verifier("Portable : le test finit et relâche le processeur", s < 300 && c.Arrets >= 1, s.ToString());
            return e.Etat;
        }

        private static void EssaiNomsCourts()
        {
            foreach (string n in new[]
            {
                "AMD Ryzen 5 5600H with Radeon Graphics|Ryzen 5 5600H", "Intel Core i5-10400F|Core i5-10400F", "Intel Core i5-10400F CPU @ 2.90GHz|Core i5-10400F",
                "NVIDIA GeForce RTX 5060 Ti|RTX 5060 Ti", "NVIDIA GeForce RTX 3060 Laptop GPU|RTX 3060", "AMD Radeon RX 7800 XT|RX 7800 XT", "Intel UHD Graphics 630|UHD Graphics 630", "|"
            })
                Verifier("Puce : " + n, NomsCourts.Puce(n.Split('|')[0]) == n.Split('|')[1], NomsCourts.Puce(n.Split('|')[0]));
            foreach (string n in new[]
            {
                "WDC PC SN730 SDBPNTY-512G-1101|WDC PC SN730", "Samsung SSD 990 PRO with Heatsink 4TB|Samsung SSD 990 PRO", "WDC WD40EZAX-00C8UB0|WDC WD40EZAX", "ST1000DM010-2EP102|ST1000DM010",
                "CT1000MX500SSD1|CT1000MX500SSD1", "KINGSTON SA400S37240G|KINGSTON SA400S37240G", "SAMSUNG MZVLB512HBJQ-000L2|SAMSUNG MZVLB512HBJQ", "SSD NVMe 1 To|SSD NVMe 1 To", "|"
            })
                Verifier("Disque : " + n, NomsCourts.Disque(n.Split('|')[0]) == n.Split('|')[1], NomsCourts.Disque(n.Split('|')[0]));
        }

        private static void EssaiProgrammes()
        {
            foreach (string n in new[] { "webwallpaper64|Wallpaper Engine", "VALORANT-Win64-Shipping|VALORANT", "svchost|Windows", "|Windows", "discord|Discord", "blender|Blender", "UnProgrammeAuNomInterminable|Un Programme Au Nom", "Interminablementlongprogramme|Interminablementl…",
                "SevenDeadlySins_Origin-Win64-Shipping|Seven Deadly Sins", "Client-Win64-Shipping|Wuthering Waves", "RobloxPlayerBeta|Roblox", "YouTube|YouTube", "GrandTheftAutoOnline_Truc|Grand Theft Auto" })
                Verifier("Nom lisible : " + n, Programmes.NomLisible(n.Split('|')[0]) == n.Split('|')[1], Programmes.NomLisible(n.Split('|')[0]));

            foreach (string n in new[] { "SevenDeadlySins|Seven Deadly Sins", "Wuthering Waves|Wuthering Waves", "Roblox|Roblox", "VALORANT  |VALORANT  ", "HollowKnightSilksong|Hollow Knight Silksong", "PUBG: BATTLEGROUNDS|PUBG: BATTLEGROUNDS" })
                Verifier("Titre lisible : " + n, Programmes.TitreLisible(n.Split('|')[0]) == n.Split('|')[1], Programmes.TitreLisible(n.Split('|')[0]));

            var s = new SuiviProgrammes();
            var t = new DateTime(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc);
            long parSeconde = 10000000L * Environment.ProcessorCount; // tout le processeur pendant une seconde
            Func<int, List<Programmes.Vue>> vues = k => new List<Programmes.Vue>
            {
                new Programmes.Vue { Id = 0, Nom = "", Temps = parSeconde * k },            // le repos ne compte pas
                new Programmes.Vue { Id = 10, Nom = "brave", Temps = parSeconde * k / 10 },
                new Programmes.Vue { Id = 11, Nom = "brave", Temps = parSeconde * k / 5 },   // deux morceaux du même programme
                new Programmes.Vue { Id = 12, Nom = "Discord", Temps = parSeconde * k / 20 },
                new Programmes.Vue { Id = 13, Nom = "calme", Temps = 500 }
            };
            s.Tour(t, vues(0));
            Verifier("Première mesure : rien à dire", s.Liste.Count == 0);
            for (int k = 3; k <= 30; k += 3) s.Tour(t.AddSeconds(k), vues(k));
            Verifier("Les morceaux d'un programme s'additionnent", s.Liste.Count == 2 && s.Liste[0].Nom == "Brave" && Math.Abs(s.Liste[0].Part - 30) < 0.5f && Math.Abs(s.Liste[1].Part - 5) < 0.5f,
                string.Join(", ", s.Liste.Select(g => g.Nom + " " + g.Part).ToArray()));
            s.Tour(t.AddSeconds(33), new List<Programmes.Vue> { new Programmes.Vue { Id = 10, Nom = "autre", Temps = 100 } }); // le même numéro, repris par un autre programme
            Verifier("Programme fermé : sa part retombe", s.Liste[0].Nom == "Brave" && s.Liste[0].Part < 16, s.Liste[0].Part.ToString());
            s.Tour(t.AddSeconds(400), vues(400));
            Verifier("Après une pause, on repart sans inventer", s.Liste.All(g => g.Part <= 100));
            if (Systeme.Windows)
            {
                Stopwatch h = Stopwatch.StartNew();
                List<Programmes.Vue> l = Programmes.Lister();
                Verifier("Windows donne ses programmes", l.Any(v => v.Id == Process.GetCurrentProcess().Id && v.Nom.Length > 0), l.Count + " en " + h.ElapsedMilliseconds + " ms");
                Console.WriteLine("       " + l.Count + " programmes en " + h.ElapsedMilliseconds + " ms, chemin : " + Programmes.Chemin(Process.GetCurrentProcess().Id));
            }

            Verifier("Consommation lisible", SuiviProgrammes.Soi().Contains(" Mo, "), SuiviProgrammes.Soi());
        }

        private static void EssaiPetite()
        {
            const string valo = "valorant-win64-shipping", jeu = "sevendeadlysins_origin-win64-shipping";
            Verifier("En jeu, la petite fenêtre devient l'affichage", Superposition.Voulue(false, true, true, jeu, null));
            Verifier("Sauf sur Valorant", !Superposition.Voulue(false, true, true, valo, null) && !Superposition.Voulue(false, true, true, "VALORANT-Win64-Shipping", true));
            Verifier("Hors d'un jeu, elle reste une fenêtre normale", !Superposition.Voulue(false, true, false, "", null));
            Verifier("Sans elle ni le réglage, rien ne se pose sur un jeu", !Superposition.Voulue(false, false, true, jeu, null) && !Superposition.Voulue(false, false, true, null, true));
            Verifier("Le réglage et le raccourci gardent la main", Superposition.Voulue(true, false, true, jeu, null) && !Superposition.Voulue(true, true, true, jeu, false) && Superposition.Voulue(true, false, false, "", true));
            using (var petite = new MiniFenetre())
            {
                Rectangle e = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                var taille = new Size(200, 60);
                Verifier("Place : en bas à droite sans choix", petite.Placer(taille, null, true) == new Point(e.Right - 200, e.Bottom - 60));
                Verifier("Place : là où on l'a posée", petite.Placer(taille, new Point(e.Left + 30, e.Top + 40), true) == new Point(e.Left + 30, e.Top + 40));
            }

            var un = new[] { new Rectangle(0, 0, 1920, 1040) };
            var deux = new[] { new Rectangle(0, 0, 1920, 1040), new Rectangle(1920, 0, 1280, 984) };
            var t = new Size(300, 66);
            Verifier("Dans l'écran : on n'y touche pas", MiniFenetre.Garder(new Rectangle(new Point(500, 400), t), un) == new Point(500, 400));
            Verifier("Trop à droite et trop bas", MiniFenetre.Garder(new Rectangle(new Point(1900, 1030), t), un) == new Point(1620, 974));
            Verifier("Trop à gauche et trop haut", MiniFenetre.Garder(new Rectangle(new Point(-80, -40), t), un) == new Point(0, 0));
            Verifier("Deuxième écran", MiniFenetre.Garder(new Rectangle(new Point(2400, 300), t), deux) == new Point(2400, 300));
            Verifier("Deuxième écran débranché : elle revient", MiniFenetre.Garder(new Rectangle(new Point(2400, 300), t), un) == new Point(1620, 300));

            var r = new Reglages();
            string f = Path.Combine(Dossiers.Donnees, "mini.json");
            r.Enregistrer(f);
            Verifier("Place par défaut", Reglages.Lire(f).MiniX == int.MinValue);
            r.MiniX = -300;
            r.MiniY = 12;
            r.Enregistrer(f);
            Verifier("Place retenue", Reglages.Lire(f).MiniX == -300 && Reglages.Lire(f).MiniY == 12);
            File.WriteAllText(f, "{\"Mode\":2}");
            Verifier("Réglages de la 0.4 : pas de place inventée", Reglages.Lire(f).MiniX == int.MinValue);
        }

        private static void EssaiTeinte()
        {
            int avant = Theme.Couleur;
            bool verre = Theme.Verre;
            for (int k = 0; k < 10; k++)
            {
                Theme.Couleur = k % 5;
                Theme.Verre = k < 5;
                Verifier("Texte blanc sur l'élément choisi, " + Theme.NomsCouleurs[k % 5], Theme.Contraste(Theme.Texte, Theme.Teinte) >= 5, Theme.Contraste(Theme.Texte, Theme.Teinte).ToString("0.0"));
            }

            Theme.Couleur = avant;
            Theme.Verre = verre;
        }

        private static void EssaiFrais()
        {
            string f = Path.Combine(Dossiers.Donnees, "frais.json");
            File.Delete(f);
            var t = new DateTime(2026, 12, 24, 14, 0, 0, DateTimeKind.Utc);
            var p = new PuissanceSimulee();
            string a = p.Courant, b = p.Plans.Keys.First(k => k != a);
            var m = new ModeFrais(p, f);
            m.Tour(false, t, 4000, 50);
            Verifier("Frais coupé : on ne touche à rien", p.Ecritures == 0 && !m.Actif && !File.Exists(f));

            m.Tour(true, t, 4000, 50);
            Verifier("Frais : le processeur ne dépasse plus", m.Actif && p.Plans[a][0] == 0 && p.Plans[a][1] == 0 && File.Exists(f));
            Verifier("L'autre mode d'alimentation n'est pas touché", p.Plans[b][0] == 1 && p.Plans[b][1] == 4);
            int avant = p.Ecritures;
            for (int k = 1; k < 60; k++) m.Tour(true, t.AddSeconds(k), 3290, 60);
            Verifier("Rien n'est réécrit pour rien", p.Ecritures == avant && !m.SansEffet, p.Ecritures.ToString());

            p.Courant = b;
            m.Tour(true, t.AddSeconds(80), 3290, 60);
            Verifier("Autre mode d'alimentation : l'ancien est remis, le nouveau suit", p.Plans[a][0] == 2 && p.Plans[a][1] == 2 && p.Plans[b][0] == 0 && p.Plans[b][1] == 0);
            m.Tour(false, t.AddSeconds(81), 3290, 60);
            Verifier("Retour en Normal : tout est remis", !m.Actif && p.Plans[b][0] == 1 && p.Plans[b][1] == 4 && !File.Exists(f));

            // Coupure brutale : la note reste sur le disque, le lancement suivant remet tout.
            p.Courant = a;
            m.Tour(true, t.AddSeconds(100), 3290, 60);
            new ModeFrais(p, f).Tour(false, t.AddSeconds(200), null, null);
            Verifier("Après une coupure, le réglage d'avant revient", p.Plans[a][0] == 2 && p.Plans[a][1] == 2 && !File.Exists(f));
            m = new ModeFrais(p, f);
            m.Tour(true, t.AddSeconds(300), 3290, 60);
            m = new ModeFrais(p, f);
            m.Tour(true, t.AddSeconds(400), 3290, 60);
            Verifier("Après une coupure, Frais continue sans oublier la valeur d'avant", m.Actif && Fichiers.LireJson<ReglageGarde>(f).Secteur == 2);
            p.Plans[a][0] = 3; // quelqu'un d'autre a changé le réglage
            m.Rendre();
            Verifier("Un réglage changé entre-temps n'est pas écrasé", p.Plans[a][0] == 3 && p.Plans[a][1] == 2);

            p = new PuissanceSimulee { Sourd = true };
            m = new ModeFrais(p, f);
            m.Tour(true, t, 4000, 50);
            Verifier("Windows refuse : on le dit, rien ne change", m.Refuse && !m.Actif && p.Plans[a][0] == 2);
            p.Sourd = false;
            m.Tour(true, t.AddSeconds(5), 4000, 50);
            Verifier("Pas de nouvel essai tout de suite", m.Refuse);
            m.Tour(true, t.AddSeconds(70), 4000, 50);
            Verifier("Nouvel essai une minute après", m.Actif && !m.Refuse);
            for (int k = 0; k < 20; k++) m.Tour(true, t.AddSeconds(71 + k), 4100, 60);
            Verifier("Le processeur dépasse quand même : on le dit", m.SansEffet);
            for (int k = 0; k < 20; k++) m.Tour(true, t.AddSeconds(100 + k), 3290, 60);
            Verifier("Il s'est calmé : on ne le dit plus", !m.SansEffet);
            for (int k = 0; k < 20; k++) m.Tour(true, t.AddSeconds(130 + k), 4100, 4);
            Verifier("Au repos, la vitesse ne veut rien dire", !m.SansEffet);
            m.Rendre();
            p.Courant = null;
            m.Tour(true, t.AddSeconds(300), 4100, 4);
            Verifier("Mode d'alimentation illisible", m.Refuse && !m.Actif);
            File.WriteAllText(f, "{\"Plan\":\"n'importe quoi\"}");
            new ModeFrais(new PuissanceSimulee(), f).Rendre();
            File.Delete(f);
        }

        private static void EssaiParJeu()
        {
            Raison pourquoi;
            bool parJeu;
            var jour = new DateTime(2026, 12, 24, 14, 0, 0);
            var r = new Reglages { TypePc = 1, Mode = (int)Mode.Equilibre, ModeJeu = true };
            r.Jeux.Add(new ReglageJeu { Cle = "roblox", Nom = "Roblox", Mode = (int)Mode.Silencieux, Frais = 0 });
            Verifier("Ce jeu a son mode", Automatisme.Choisir(r, true, jour, out pourquoi, "roblox") == Mode.Silencieux && pourquoi == Raison.CeJeu);
            Verifier("Un autre jeu suit la règle générale", Automatisme.Choisir(r, true, jour, out pourquoi, "valorant") == Mode.Performance && pourquoi == Raison.Jeu);
            r.ModeJeu = false;
            Verifier("Marche même sans la règle générale", Automatisme.Choisir(r, true, jour, out pourquoi, "roblox") == Mode.Silencieux);
            Verifier("Jeu fini : retour au choix", Automatisme.Choisir(r, false, jour, out pourquoi, "roblox") == Mode.Equilibre && pourquoi == Raison.Choisi);
            Verifier("Sur une tour, jamais de mode Frais", !Automatisme.Frais(r, true, "roblox", out parJeu) && !parJeu);
            r.TypePc = 2;
            r.Frais = true;
            Verifier("Portable : Normal pour ce jeu", !Automatisme.Frais(r, true, "roblox", out parJeu) && parJeu);
            Verifier("Portable : Frais pour les autres", Automatisme.Frais(r, true, "valorant", out parJeu) && !parJeu);
            Verifier("Portable : Frais hors jeu", Automatisme.Frais(r, false, "roblox", out parJeu) && !parJeu);
            Verifier("Portable : les ventilos restent au BIOS", Automatisme.Choisir(r, true, jour, out pourquoi, "roblox") == Mode.Bios);

            string f = Path.Combine(Dossiers.Donnees, "jeux-r.json");
            r.Enregistrer(f);
            Reglages lu = Reglages.Lire(f);
            Verifier("Gardé dans les réglages", lu.Jeux.Count == 1 && lu.Jeux[0].Mode == 1 && lu.Jeux[0].Frais == 0 && lu.Frais);
            File.WriteAllText(f, "{\"Mode\":2,\"Jeux\":[{\"Cle\":\"a\"},{\"Cle\":\"a\",\"Mode\":3},{\"Mode\":1},null,{\"Cle\":\"b\",\"Mode\":77,\"Frais\":9}]}");
            lu = Reglages.Lire(f);
            Verifier("Fichier abîmé : on garde ce qui a un sens", lu.Jeux.Count == 2 && lu.Jeux.All(j => j.Mode == -1 && j.Frais == -1 && j.Nom != null) && lu.ChercherMaj);

            Reglages copie = r.Copie();
            copie.Jeux[0].Mode = 4;
            Verifier("Une copie ne change pas l'original", r.Jeux[0].Mode == 1);

            var d = new DialogueJeux(copie, new List<JeuVu> { new JeuVu { Cle = "valorant", Nom = "VALORANT" } }, () => { });
            var v = new JeuVu { Cle = "valorant", Nom = "VALORANT" };
            d.Choisir(v, 2);
            Verifier("Portable : choix 2, Frais", copie.Jeu("valorant").Frais == 1 && copie.Jeu("valorant").Mode == -1);
            d.Choisir(v, 0);
            Verifier("Comme d'habitude : oublié", copie.Jeu("valorant") == null);
            copie.TypePc = 1;
            d.Choisir(v, 3);
            Verifier("Tour : choix 3, Performance", copie.Jeu("valorant").Mode == (int)Mode.Performance);

            File.Delete(Dossiers.Jeux);
            List<JeuVu> l = JeuxVus.Lire();
            for (int k = 0; k < 50; k++) l = JeuxVus.Noter(l, "jeu" + k, "Jeu " + k, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(k));
            l = JeuxVus.Noter(l, "jeu45", "Jeu 45 bis", new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc));
            Verifier("Quarante jeux au plus, le dernier devant", l.Count == 40 && l[0].Nom == "Jeu 45 bis" && l.Count(j => j.Cle == "jeu45") == 1 && JeuxVus.Lire().Count == 40);
            File.Delete(Dossiers.Jeux);
        }

        private static void EssaiMaj()
        {
            foreach (string n in new[] { "compte/alize|compte/alize", "# note\r\n\r\nhttps://github.com/compte/alize/\r\n|compte/alize", "|", "# rien|", "compte|", "compte/alize/../x|", "http://autre.fr/a/b|", "a b/c|" })
                Verifier("Dépôt : " + n.Replace("\r\n", " "), MiseAJour.Valider(n.Split('|')[0]) == n.Split('|')[1], MiseAJour.Valider(n.Split('|')[0]));
            Verifier("0.10 est après 0.9", MiseAJour.Numero("v0.10") > MiseAJour.Numero("0.9") && MiseAJour.Numero("0.6") == MiseAJour.Numero("v0.6.0") && MiseAJour.Numero("bientôt") == null);

            byte[] fichier = Enumerable.Range(0, 300000).Select(k => (byte)(k * 7)).ToArray();
            string bonne;
            using (var h = System.Security.Cryptography.SHA256.Create()) bonne = BitConverter.ToString(h.ComputeHash(fichier)).Replace("-", "").ToLowerInvariant();
            string api = MiseAJour.Api, site = MiseAJour.Site, depot = MiseAJour.Depot;
            var serveur = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            serveur.Start();
            string racine = "http://127.0.0.1:" + ((System.Net.IPEndPoint)serveur.LocalEndpoint).Port + "/";
            string reponse = "";
            string agent = "";
            bool coupe = false;
            var fil = new System.Threading.Thread(() =>
            {
                try
                {
                    while (true)
                        using (var c = serveur.AcceptTcpClient())
                        using (var flux = c.GetStream())
                        {
                            var lu = new StringBuilder();
                            var o = new byte[2048];
                            while (!lu.ToString().Contains("\r\n\r\n"))
                            {
                                int n = flux.Read(o, 0, o.Length);
                                if (n <= 0) break;
                                lu.Append(Encoding.ASCII.GetString(o, 0, n));
                            }

                            string q = lu.ToString();
                            agent = q.Split('\n').FirstOrDefault(x => x.StartsWith("User-Agent")) ?? "";
                            byte[] corps = q.Contains("/releases/latest") ? Encoding.UTF8.GetBytes(reponse) : fichier;
                            bool absent = q.Contains("/releases/latest") && reponse.Length == 0;
                            byte[] tete = Encoding.ASCII.GetBytes("HTTP/1.1 " + (absent ? "404 Not Found" : "200 OK") + "\r\nContent-Length: " + corps.Length + "\r\nConnection: close\r\n\r\n");
                            flux.Write(tete, 0, tete.Length);
                            flux.Write(corps, 0, coupe ? corps.Length / 3 : corps.Length);
                        }
                }
                catch (Exception)
                {
                    // le serveur est arrêté
                }
            }) { IsBackground = true };
            fil.Start();
            try
            {
                MiseAJour.Api = racine + "repos/";
                MiseAJour.Site = racine;
                MiseAJour.Depot = "compte/alize";
                Func<string, string, string, long, string> publier = (v, nom, empreinte, taille) => "{\"url\":\"x\",\"tag_name\":\"" + v + "\",\"draft\":false,\"prerelease\":false,\"body\":\"é\",\"assets\":[{\"name\":\"notes.txt\",\"size\":3},{\"name\":\"" + nom
                    + "\",\"size\":" + taille + ",\"digest\":\"sha256:" + empreinte + "\",\"browser_download_url\":\"" + racine + "compte/alize/releases/download/" + v + "/" + nom + "\"}]}";
                bool joint;
                Verifier("Rien de publié", MiseAJour.Chercher(out joint) == null && joint);
                reponse = publier("v99.1", "Alize.exe", bonne, fichier.Length);
                Sortie s = MiseAJour.Chercher(out joint);
                Verifier("GitHub a répondu", joint);
                Verifier("Une nouvelle version est trouvée", s != null && s.Version == "99.1" && s.Taille == fichier.Length && s.Empreinte == bonne);
                Verifier("GitHub reçoit seulement le nom de l'appli", agent.Trim() == "User-Agent: Alize/" + Alize.Programme.Version, agent);
                foreach (string mauvaise in new[] { publier("v0.1", "Alize.exe", bonne, 9), publier("v" + Alize.Programme.Version, "Alize.exe", bonne, 9), publier("v99.1", "autre.exe", bonne, 9), publier("v99.1", "Alize.exe", "abc", 9), publier("v99.1", "Alize.exe", bonne, 900000000),
                    publier("v99.1", "Alize.exe", bonne, 9).Replace("\"draft\":false", "\"draft\":true"), publier("v99.1", "Alize.exe", bonne, 9).Replace("\"prerelease\":false", "\"prerelease\":true"), publier("v99.1", "Alize.exe", bonne, 9).Replace(racine, "http://ailleurs.fr/"), "{}", "[]", "du texte" })
                {
                    reponse = mauvaise;
                    Verifier("Publication refusée", MiseAJour.Chercher() == null, mauvaise);
                }

                string vers = Path.Combine(Dossiers.Donnees, "nouvelle.exe");
                var pas = new List<int>();
                if (!Systeme.Windows)
                {
                    Verifier("Téléchargée et vérifiée", MiseAJour.Telecharger(s, vers, pas.Add) == null && File.ReadAllBytes(vers).SequenceEqual(fichier) && pas.Last() == 100);
                    File.Delete(vers);
                }
                else Verifier("Un fichier qui n'est pas Alizé est refusé", MiseAJour.Telecharger(s, vers, pas.Add) != null && !File.Exists(vers));

                Verifier("Mauvaise empreinte : refusé et effacé", MiseAJour.Telecharger(new Sortie { Version = "99.1", Adresse = s.Adresse, Taille = s.Taille, Empreinte = new string('0', 64) }, vers, pas.Add) != null && !File.Exists(vers));
                Verifier("Trop gros : refusé et effacé", MiseAJour.Telecharger(new Sortie { Version = "99.1", Adresse = s.Adresse, Taille = 1000, Empreinte = bonne }, vers, pas.Add) != null && !File.Exists(vers));
                reponse = publier("v" + Alize.Programme.Version, "Alize.exe", bonne, 9);
                Verifier("À jour : GitHub a bien répondu", MiseAJour.Chercher(out joint) == null && joint);
                reponse = "du texte";
                Verifier("Réponse abîmée : on ne dit pas « à jour »", MiseAJour.Chercher(out joint) == null && !joint);
                MiseAJour.Api = "http://127.0.0.1:1/repos/";
                Verifier("Pas d'Internet : on ne dit pas « à jour »", MiseAJour.Chercher(out joint) == null && !joint);
                MiseAJour.Api = racine + "repos/";
                coupe = true;
                Verifier("Connexion coupée : refusé et effacé", MiseAJour.Telecharger(s, vers, pas.Add) != null && !File.Exists(vers));
            }
            finally
            {
                serveur.Stop();
                MiseAJour.Api = api;
                MiseAJour.Site = site;
                MiseAJour.Depot = depot;
            }

            var h0 = new DateTime(2026, 12, 24, 18, 0, 0, DateTimeKind.Utc);
            Verifier("Première ouverture : on cherche tout de suite", MiseAJour.Due(h0, DateTime.MinValue, true) && MiseAJour.Due(h0, DateTime.MinValue, false));
            Verifier("Fenêtre rouverte : au plus une fois par heure", !MiseAJour.Due(h0.AddMinutes(59), h0, true) && MiseAJour.Due(h0.AddMinutes(60), h0, true));
            Verifier("Près de l'horloge : une fois par jour", !MiseAJour.Due(h0.AddHours(23), h0, false) && MiseAJour.Due(h0.AddHours(24), h0, false));
            Verifier("Horloge du PC reculée : on cherche quand même", MiseAJour.Due(h0.AddDays(-3), h0, true));
            Verifier("Sans dépôt, Alizé ne cherche rien", MiseAJour.Possible || MiseAJour.Chercher() == null);
        }

        private static void EssaiComparer()
        {
            Func<float, float, Mode, string> dire = (avant, max, mode) => DialogueEssai.Comparer(new EtatEssai { Max = max, Mode = Mode.Equilibre, Avant = new EssaiGarde { Quand = "2026-12-12T18:00:00", Mode = (int)mode, Degres = avant } }).Trim();
            Verifier("Moins chaud", dire(80, 74, Mode.Equilibre) == "6° de moins qu'au test précédent, le 12 décembre.", dire(80, 74, Mode.Equilibre));
            Verifier("Plus chaud, autre mode", dire(70, 74.4f, Mode.Silencieux) == "4° de plus qu'au test précédent, le 12 décembre en mode Silencieux.", dire(70, 74.4f, Mode.Silencieux));
            Verifier("Pareil à un degré près", dire(75, 74, Mode.Equilibre) == "Autant qu'au test précédent, le 12 décembre.", dire(75, 74, Mode.Equilibre));
            Verifier("Premier test : rien à comparer", DialogueEssai.Comparer(new EtatEssai { Max = 80 }) == "");
            Verifier("Portable : on compare la fin du test, pas la pointe", EssaiRefroidissement.Resume(new EtatEssai { Portable = true, Max = 97, Stable = 84 }) == 84);
            Fichiers.EcrireJson(Dossiers.Essais, new List<EssaiGarde> { new EssaiGarde { Quand = "2026-12-12T18:00:00", Mode = 2, Portable = true, Degres = 84 } });
            List<EssaiGarde> l = Fichiers.LireJson<List<EssaiGarde>>(Dossiers.Essais);
            Verifier("Test gardé puis relu", l.Count == 1 && l[0].Portable && l[0].Degres == 84 && l[0].Date == new DateTime(2026, 12, 12, 18, 0, 0));
            File.Delete(Dossiers.Essais);
        }

        private static void EssaiPortable()
        {
            // Le type de PC et le seuil d'alerte.
            var r = new Reglages();
            Verifier("Type pas encore choisi au départ", r.TypePc == 0 && !r.Portable);
            r.ChoisirType(true);
            Verifier("Portable : l'alerte monte à 95°", r.Portable && r.SeuilAlerte == 95);
            r.ChoisirType(false);
            Verifier("Retour à la tour : l'alerte redescend", !r.Portable && r.SeuilAlerte == 85);
            r.SeuilAlerte = 78;
            r.ChoisirType(true);
            Verifier("Un seuil choisi à la main est gardé", r.SeuilAlerte == 78);
            string f = Path.Combine(Dossiers.Donnees, "type.json");
            r.CodeLangue = "en";
            r.Enregistrer(f);
            Reglages l = Reglages.Lire(f);
            Verifier("Type et langue relus", l.Portable && l.CodeLangue == "en" && l.SeuilAlerte == 78);
            var autre = new Reglages();
            autre.ChoisirType(false);
            autre.Reprendre(l, "");
            Verifier("Import : la langue passe, pas le type de PC", autre.CodeLangue == "en" && !autre.Portable);

            // Les ventilos d'un portable ne sont jamais touchés.
            r.Mode = (int)Mode.Performance;
            r.ModeJeu = r.ModeNuit = true;
            Raison pourquoi;
            Verifier("Portable : toujours le BIOS", Automatisme.Choisir(r, true, new DateTime(2026, 12, 20, 23, 0, 0), out pourquoi) == Mode.Bios && pourquoi == Raison.Choisi);
            var m = new MaterielSimule(false);
            Reglages p = Prets(m, Mode.Performance);
            p.TypePc = 2;
            Instantane dernier = new Instantane();
            var moteur = new Moteur(() => m, p, false, new EcranSimule(), x => new ChargeSimulee(m));
            moteur.Publie += i => dernier = i;
            moteur.Demarrer();
            Attendre(() => dernier.Pret, 10);
            moteur.Verifier();
            System.Threading.Thread.Sleep(3500);
            Verifier("Portable : le moteur ne prend aucun ventilo", dernier.Portable && dernier.ModeEffectif == Mode.Bios && !dernier.VerificationEnCours && !m.Commande(0).HasValue && !m.Commande(1).HasValue);
            moteur.TesterRefroidissement();
            Attendre(() => dernier.Essai.EnCours, 4);
            Verifier("Portable : le test de refroidissement marche quand même", dernier.Essai.EnCours && dernier.Essai.Portable);
            moteur.Arreter();
            Verifier("Portable : processeur relâché à la fermeture", !m.AFond);

            // Le verdict se fait sur la fin du test, pas sur la pointe du début.
            EtatEssai e = ChaufferPortable(s => s < 15 ? 48 : s < 20 ? 97 : 84);
            Verifier("Pointe à 97° puis 84° : bon", e.Verdict == Verdict.Bon && e.Max == 97 && Math.Abs(e.Stable - 84) < 0.1f, e.Verdict + " " + e.Stable);
            Verifier("76° : très bon", ChaufferPortable(s => s < 15 ? 45 : 76).Verdict == Verdict.TresBon);
            Verifier("93° : juste", ChaufferPortable(s => s < 15 ? 45 : 93).Verdict == Verdict.Juste);
            e = ChaufferPortable(s => s < 15 ? 45 : 99);
            Verifier("Collé à 99° : arrêt en une dizaine de secondes", e.Verdict == Verdict.TropChaud && e.Secondes < 15, e.Verdict + " " + e.Secondes);
            Verifier("104° : arrêt immédiat", ChaufferPortable(s => s < 30 ? 45 : 104).Verdict == Verdict.TropChaud);

            Theme.Portable = true;
            Verifier("92° : ça chauffe sur un portable", Theme.Niveau(92, Famille.Processeur) == 2);
            Theme.Portable = false;
            Verifier("92° : trop chaud sur une tour", Theme.Niveau(92, Famille.Processeur) == 3);
        }

        private static void EssaiLangue()
        {
            var textes = (Dictionary<string, string>)typeof(Langue).GetField("Textes", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            foreach (KeyValuePair<string, string> t in textes)
            {
                Func<string, string> trous = x => string.Join(",", System.Text.RegularExpressions.Regex.Matches(x, @"\{\d\}").Cast<System.Text.RegularExpressions.Match>().Select(y => y.Value).Distinct().OrderBy(y => y).ToArray());
                Verifier("Mêmes trous : " + t.Key, trous(t.Key) == trous(t.Value), t.Value);
                Verifier("Traduit : " + t.Key, t.Value.Trim().Length > 0 && !t.Value.Contains("—"));
            }

            Langue.Choisir("en");
            Verifier("Anglais", Langue.T("Réglages") == "Settings" && Francais.Heure(7) == "07:00" && Francais.Tours(1234) == "1,234 rpm" && Francais.NomMode(Mode.Silencieux) == "Quiet", Francais.Tours(1234));
            foreach (string n in new[] { "Ventilo 1|Fan 1", "Ventilo boîtier 2 ou pompe|Case fan 2 or pump", "Ventirad du processeur|CPU cooler", "Pompe|Pump", "Avant haut|Avant haut", "Ventilo du haut|Ventilo du haut" })
            {
                string[] d = n.Split('|');
                Verifier("Nom traduit : " + d[0], Langue.Renommer(d[0], true) == d[1] && Langue.Renommer(d[1], false) == d[0], Langue.Renommer(d[0], true));
            }

            Verifier("Phrase à trous", Langue.F("Mode {0} le temps de ta partie.", "Quiet") == "Quiet mode while you play.");
            string bilan = PageHistorique.Texte(new Bilan { Nom = "Game", Minutes = 72, CpuMax = 91.4f, GpuMax = 78, MinutesChaudes = 3, VentilosMoyen = 64, Seuil = 90 });
            Verifier("Bilan en anglais", bilan.Contains("Processor: 91° at most") && bilan.Contains("Above 90°"), bilan);
            Langue.Choisir("fr");
            Verifier("Retour au français", Langue.T("Réglages") == "Réglages" && Francais.Heure(7) == "7 h" && Francais.Tours(1234) == "1\u00A0234 tr/min");
        }

        private static List<JourMesure> Jours(int n, Func<int, double> ecart, int cle = 4, int minutes = 60)
        {
            return Enumerable.Range(0, n).Select(j => new JourMesure { Jour = 1000 + j, Cle = cle, N = minutes, Somme = minutes * ecart(j) }).ToList();
        }

        private static void EssaiPoussiere()
        {
            Func<List<JourMesure>, EtatPoussiere> juger = j => new SuiviPoussiere(j, null).Evaluer();
            EtatPoussiere e = juger(null);
            Verifier("Au début : pas encore sûr, dix jours à attendre", e.Avis == Poussiere.PasEncoreSur && e.JoursManquants == 10);
            Verifier("Six jours : encore quatre", juger(Jours(6, j => 10)).JoursManquants == 4);
            Verifier("Journées trop courtes ignorées", juger(Jours(20, j => 10, 4, 3)).JoursManquants == 10);
            Verifier("Stable : rien à signaler", juger(Jours(20, j => 10 + 0.3 * (j % 3))).Avis == Poussiere.Propre);
            Verifier("+4° : à surveiller", juger(Jours(20, j => j < 10 ? 10 : 14)).Avis == Poussiere.ASurveiller);
            e = juger(Jours(20, j => j < 10 ? 10 : 16));
            Verifier("+6° : à nettoyer", e.Avis == Poussiere.ANettoyer && Math.Abs(e.Ecart - 6) < 0.3f, e.Ecart.ToString());
            e = juger(Jours(20, j => j % 2 == 0 ? 4 : 18));
            Verifier("Trop variable : pas encore sûr", e.Avis == Poussiere.PasEncoreSur && e.TropVariable, e.Avis + "");
            Verifier("On compare à mode et charge égaux", juger(Jours(6, j => 10, 4).Concat(Jours(6, j => 25, 5)).ToList()).Avis == Poussiere.PasEncoreSur);

            // Bout en bout : douze soirées, puis la même chose avec six degrés de plus.
            int enregistre = 0;
            var s = new SuiviPoussiere(null, l => enregistre = l.Count);
            for (int jour = 0; jour < 12; jour++)
                for (int sec = 0; sec < 1800; sec++)
                    s.Noter(new DateTime(2026, 12, 1, 19, 0, 0, DateTimeKind.Utc).AddDays(jour).AddSeconds(sec), jour < 6 ? 50 : 56.5f, 35, 10, Mode.Equilibre);
            e = s.Evaluer();
            Verifier("Douze soirées mesurées en vrai", e.Avis == Poussiere.ANettoyer && enregistre >= 10, e.Avis + " " + e.Ecart + " " + enregistre);
            var ete = new SuiviPoussiere(null, null);
            for (int jour = 0; jour < 12; jour++)
                for (int sec = 0; sec < 1800; sec++)
                    ete.Noter(new DateTime(2026, 6, 1, 19, 0, 0, DateTimeKind.Utc).AddDays(jour).AddSeconds(sec), jour < 6 ? 50 : 57, jour < 6 ? 33 : 40, 10, Mode.Equilibre);
            Verifier("Une pièce plus chaude n'est pas de la poussière", ete.Evaluer().Avis == Poussiere.Propre, ete.Evaluer().Ecart.ToString());
            s.Repartir();
            Verifier("Après un nettoyage, on repart de zéro", s.Evaluer().JoursManquants == 10 && enregistre == 0);
        }

        private static void EssaiImport()
        {
            string f = Path.Combine(Dossiers.Donnees, "export.json");
            var a = new Reglages { Mode = (int)Mode.Performance, Couleur = 1, ModeNuit = true, NuitDebut = 23, CoinAffichage = 2, Theme = "classique", Taille = 110, FondFloute = true, Sons = false, CarteVerifiee = "carte A", VitesseMini = 40 };
            a.Ventilos.Add(new ReglageVentilo { Id = "x/control/0", IdTours = "x/fan/0", Nom = "Ventirad", Repond = true, ToursMax = 1500 });
            Verifier("Enregistrer", a.Enregistrer(f));
            var b = new Reglages { CarteVerifiee = "carte B" };
            b.Ventilos.Add(new ReglageVentilo { Id = "y/control/0", IdTours = "y/fan/0", Nom = "À moi", Repond = true });
            b.Reprendre(Reglages.Importer(f), "carte B");
            Verifier("Autre PC : les choix passent, pas les ventilos", b.Mode == 3 && b.Couleur == 1 && b.ModeNuit && b.NuitDebut == 23 && b.CoinAffichage == 2 && b.Theme == "classique" && b.Taille == 110 && b.FondFloute && !b.Sons && b.VitesseMini == 40
                                                                    && b.Ventilos.Count == 1 && b.Ventilos[0].Nom == "À moi" && b.CarteVerifiee == "carte B");
            var c = new Reglages();
            c.Reprendre(Reglages.Importer(f), "carte A");
            Verifier("Même carte mère : tout revient", c.Ventilos.Count == 1 && c.Ventilos[0].Nom == "Ventirad" && c.CarteVerifiee == "carte A");
            foreach (string mauvais in new[] { "{}", "{\"Mode\":3}", "[1,2]", "bonjour", "" })
            {
                File.WriteAllText(f, mauvais);
                Verifier("Refusé : " + mauvais, Reglages.Importer(f) == null);
            }

            Verifier("Fichier absent", Reglages.Importer(f + ".absent") == null);
            File.WriteAllBytes(f, new byte[2 * 1024 * 1024]);
            Verifier("Fichier énorme refusé", Reglages.Importer(f) == null);
            File.WriteAllText(f, "{\"Mode\":2,\"Theme\":\"auto\"}");
            Reglages ancien = Reglages.Lire(f);
            ancien.Enregistrer(f);
            Verifier("Réglages de la 0.1 : relus, et exportables ensuite", ancien.Mode == 2 && ancien.Theme == "transparent" && ancien.Taille == 100 && ancien.Sons && Reglages.Importer(f) != null);
        }

        /// <summary>Coupure, fichier abîmé, disque plein : les réglages ne se perdent jamais.</summary>
        private static void EssaiSauvegarde()
        {
            string f = Path.Combine(Dossiers.Donnees, "garde", "reglages.json");
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            Func<int, Reglages> avec = s => new Reglages { SeuilAlerte = s, TypePc = 1 };
            avec(70).Enregistrer(f);
            avec(71).Enregistrer(f);
            Verifier("Une version de secours reste à côté", Reglages.Lire(f).SeuilAlerte == 71 && File.Exists(Fichiers.Secours(f)) && !File.Exists(Fichiers.Nouveau(f)));

            byte[] bon = File.ReadAllBytes(f);
            foreach (int reste in new[] { 0, 1, bon.Length / 2, bon.Length - 1 })
            {
                File.WriteAllBytes(f, bon.Take(reste).ToArray());
                Verifier("Fichier coupé à " + reste + " octets : rien n'est perdu", (Reglages.Lire(f).SeuilAlerte == 70 || reste == bon.Length - 1 && Reglages.Lire(f).SeuilAlerte == 71) && !Reglages.Lire(f).Perdus); // il ne manque que l'accolade : certains lecteurs s'en passent
            }

            File.WriteAllBytes(f, new byte[bon.Length]);
            Verifier("Fichier rempli de zéros : le secours est repris", Reglages.Lire(f).SeuilAlerte == 70);
            File.Delete(f);
            Verifier("Fichier disparu : le secours est repris", Reglages.Lire(f).SeuilAlerte == 70);
            File.WriteAllBytes(f, new byte[3]);
            Fichiers.Reparer<Reglages>(f);
            Verifier("Réparé au lancement, sans abîmer le secours", Reglages.Lire(f).SeuilAlerte == 70 && Fichiers.LireJson<Reglages>(Fichiers.Secours(f), false).SeuilAlerte == 70 && File.Exists(Fichiers.Illisible(f)));

            // Coupée juste avant de mettre la nouvelle version en place, puis pendant qu'elle l'écrivait
            File.WriteAllBytes(Fichiers.Nouveau(f), bon);
            Verifier("Écriture finie mais pas en place : elle compte", Reglages.Lire(f).SeuilAlerte == 71);
            Fichiers.Reparer<Reglages>(f);
            Verifier("Elle est mise en place au lancement", !File.Exists(Fichiers.Nouveau(f)) && Reglages.Lire(f).SeuilAlerte == 71);
            File.WriteAllBytes(Fichiers.Nouveau(f), bon.Take(40).ToArray());
            Verifier("Écriture coupée au milieu : l'ancienne reste", Reglages.Lire(f).SeuilAlerte == 71);
            File.Delete(Fichiers.Nouveau(f));

            File.WriteAllText(f, "{");
            File.WriteAllText(Fichiers.Secours(f), "{");
            Verifier("Tout est illisible : on le sait", Reglages.Lire(f).Perdus);

            string dehors = Path.Combine(Dossiers.Donnees, "garde", "export.json");
            avec(72).Exporter(dehors);
            avec(73).Exporter(dehors);
            Verifier("Export : rien d'autre à côté", Reglages.Importer(dehors).SeuilAlerte == 73 && !File.Exists(Fichiers.Secours(dehors)));

            // L'enregistreur : tout de suite, et le dernier changement gagne
            var ecrits = new List<int>();
            bool panne = false;
            var dit = new List<bool>();
            var e = new Enregistreur(r =>
            {
                lock (ecrits)
                {
                    if (panne) return false;
                    ecrits.Add(r.SeuilAlerte);
                    return true;
                }
            }) { Change = x => { lock (dit) dit.Add(x); } };
            e.Demander(avec(60));
            Thread.Sleep(120);
            lock (ecrits) Verifier("Écrit tout de suite", ecrits.SequenceEqual(new[] { 60 }));
            for (int s = 61; s <= 90; s++)
            {
                e.Demander(avec(s));
                Thread.Sleep(20);
            }

            lock (ecrits) Verifier("Écrit pendant qu'on glisse, sans tout écrire", ecrits.Count >= 3 && ecrits.Count <= 10);
            Thread.Sleep(400);
            lock (ecrits) Verifier("La dernière valeur est écrite", ecrits.Last() == 90);
            lock (ecrits) panne = true;
            e.Demander(avec(91));
            Thread.Sleep(1300);
            lock (dit) Verifier("Trois échecs : c'est dit, une seule fois", dit.SequenceEqual(new[] { true }) && e.Echec);
            Verifier("À la fermeture, l'échec est connu", !e.Vider());
            lock (ecrits) panne = false;
            Verifier("Le changement n'est pas oublié", e.Vider() && ecrits.Last() == 91 && !e.Echec);
            lock (dit) Verifier("Le retour est dit aussi", dit.SequenceEqual(new[] { true, false }));
            Verifier("Rien à écrire : tout va bien", e.Vider());
        }

        /// <summary>Le zoom suit la même règle que Plein Régime.</summary>
        private static void EssaiEchelle()
        {
            float avant = Echelle.Fenetre;
            try
            {
                foreach (int taille in new[] { 90, 100, 110, 120 })
                    for (int l = 640; l <= 2600; l += 7)
                        foreach (int h in new[] { 460, 700, 800, 900, 1040, 1400 })
                        {
                            Echelle.Taille = taille / 100f;
                            Echelle.Adapter(l, h);
                            if (l >= 1000)
                            {
                                double v = Math.Min(1.6, Math.Max(1000 / 1180.0, Math.Min(l / 1180.0, Math.Max(1, h / 800.0)))) * taille / 100;
                                v = Math.Floor(Math.Max(0.76, Math.Min(v, l / 1000.0)) * 50 + 0.01) / 50;
                                Verifier("Même zoom que Plein Régime : " + l + "x" + h + " à " + taille, Math.Abs(v - Echelle.Fenetre) < 0.021);
                            }

                            Verifier("Toute la largeur reste visible : " + l + " à " + taille, l / Echelle.Fenetre >= 624 && Echelle.Fenetre >= 0.759f);
                        }

                Echelle.Taille = 1;
                Echelle.Adapter(Echelle.Largeur, Echelle.Hauteur);
                Verifier("Taille de départ : 100 %", Math.Abs(Echelle.Fenetre - 1) < 0.001f);
            }
            finally
            {
                Echelle.Taille = 1;
                Echelle.Fenetre = avant;
                Police.Vider();
                Relief.Vider();
            }
        }

        private static void EssaiVitre()
        {
            string un = Path.Combine(Dossiers.Donnees, "a.exe"), deux = Path.Combine(Dossiers.Donnees, "b.exe");
            Directory.CreateDirectory(Dossiers.Donnees);
            File.WriteAllBytes(un, new byte[] { 1, 2, 3 });
            File.WriteAllBytes(deux, new byte[] { 1, 2, 3 });
            Verifier("Même fichier : déjà installé", Installation.Identiques(un, deux));
            File.WriteAllBytes(deux, new byte[] { 1, 2, 4 });
            Verifier("Autre fichier : à installer", !Installation.Identiques(un, deux) && !Installation.Identiques(un, deux + ".absent"));

            // Sous un texte, la clarté ne dépasse pas 72 sur 255, quel que soit le Bureau.
            foreach (bool floute in new[] { false, true })
            {
                float avant = 0;
                for (int c = 0; c <= 255; c += 5)
                {
                    float f = Fond.FumeePour(c, floute), vu = (c * 0.92f * (1 - f) + 14 * f) * (1 - 14 / 255f) + 14;
                    Verifier("Lisible devant une clarté de " + c, vu <= 73.5f, "clarté " + vu + ", fumée " + f);
                    Verifier("Plus c'est clair, plus le verre fonce", f >= avant, c + " : " + f);
                    avant = f;
                }
            }

            Verifier("Devant du noir, le verre flouté reste léger", Fond.FumeePour(0, true) < 0.16f);

            // On retrouve le Bureau d'après ce qui est affiché.
            foreach (int a in new[] { 20, 120, 200 })
                foreach (int fond in new[] { 0, 90, 255 })
                {
                    int d = a / 8, dessin = (a << 24) | (d << 16) | (d << 8) | d, v = d + (int)Math.Round(fond * (1 - a / 255.0));
                    float lu = Vitre.Derriere((v << 16) | (v << 8) | v, dessin);
                    Verifier("Clarté du Bureau retrouvée", Math.Abs(lu - fond) < 4, "opacité " + a + " : " + lu + " au lieu de " + fond);
                }

            Verifier("Trop opaque : pas de mesure", float.IsNaN(Vitre.Derriere(0, unchecked((int)0xF0000000))));

            // La mire doit toujours se voir, quel que soit le Bureau.
            foreach (Color c in new[] { Color.Black, Color.White, Color.Gray, Color.FromArgb(200, 30, 128) })
            {
                Color m = ControleVitre.Contraire(Color.FromArgb((int)(c.R * 0.92), (int)(c.G * 0.92), (int)(c.B * 0.92)), 20 << 24);
                Verifier("Mire visible sur " + c.Name, Math.Max(Math.Abs(m.R - c.R), Math.Max(Math.Abs(m.G - c.G), Math.Abs(m.B - c.B))) >= 70, m.ToString());
            }

            Verifier("Mélange de points", Toile.Melanger(0x14000000, unchecked((int)0xFFFFFFFF), 0) == 0x14000000 && Toile.Melanger(0x14000000, unchecked((int)0xFFFFFFFF), 1) == -1
                && Toile.Melanger(0, unchecked((int)0xFF804020), 0.5f) == unchecked((int)0x80402010), Toile.Melanger(0, unchecked((int)0xFF804020), 0.5f).ToString("X8"));

            // Lire puis écrire un morceau ne déplace rien.
            using (var b = new Bitmap(40, 30, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                var z = new Rectangle(7, 11, 20, 9);
                var px = new int[z.Width * z.Height];
                for (int i = 0; i < px.Length; i++) px[i] = unchecked((int)0xFF000000) | i;
                Toile.Ecrire(b, z, px);
                Verifier("Morceau d'image au bon endroit", Toile.Lire(b, z).SequenceEqual(px) && Toile.Lire(b, new Rectangle(0, 0, 40, 1)).All(p => p == 0) && b.GetPixel(8, 11).B == 1);
                foreach (Rectangle r in new[] { new Rectangle(0, 0, 40, 30), new Rectangle(3, 3, 5, 5), new Rectangle(39, 29, 1, 1) })
                    Verifier("Flou à la bonne taille", Flou.Reduire(b, r, 8).Length == r.Width * r.Height);
            }

            foreach (string nom in new[] { "image.icone.ico", "image.fond.png", "police.OnestBold.ttf" })
                Verifier("Dans l'exe : " + nom, typeof(Alize.Programme).Assembly.GetManifestResourceNames().Contains(nom));
            Verifier("Les quatre graisses de la police", Police.Etat == "4 sur 4", Police.Etat);
        }

        private static void EssaiSons()
        {
            byte[] w = Sons.Fabriquer(new[] { new[] { 1250f, 0.060f, 0.36f } });
            Verifier("Son bien formé", w.Length == 44 + 2 * (1920 + 320) && w[0] == 'R' && w[8] == 'W' && BitConverter.ToInt32(w, 24) == 32000 && BitConverter.ToInt32(w, 40) == w.Length - 44 && BitConverter.ToInt16(w, 22) == 1);
            int fort = Enumerable.Range(0, 1920).Max(i => Math.Abs((int)BitConverter.ToInt16(w, 44 + 2 * i)));
            Verifier("Son discret, sans saturer", fort > 3000 && fort < 9000, fort.ToString());
            if (Systeme.Windows) return;

            Sons.Actifs = true;
            Sons.Joues.Clear();
            int clics = 0;
            var b = new Bouton("Essai", Genre.Verre, 34, () => clics++);
            b.Activer();
            var p = new Bouton("Choisie", Genre.Choisi, 28, () => clics++) { Exclusif = true };
            p.Activer();
            Verifier("Déjà choisie : ni son, ni action", clics == 1 && Sons.Joues.Count == 1 && Sons.Joues[0] == Son.Clic);
            new Interrupteur("Oui", null, null).Activer();
            Verifier("Interrupteur : deux notes", Sons.Joues.Last() == Son.Bascule);
            var s = new Segments("a", "b") { Zone = new RectangleF(0, 0, 200, 34) };
            s.Change = i => s.Choisi = i;
            s.Relacher(new PointF(30, 17));
            Verifier("Segment déjà choisi : rien", Sons.Joues.Count == 2);
            s.Relacher(new PointF(170, 17));
            Verifier("Autre segment : un clic", Sons.Joues.Count == 3 && s.Choisi == 1);
            Sons.Actifs = false;
            b.Activer();
            Sons.Jouer(Son.Alerte);
            Verifier("Sons coupés : seule l'alerte passe", Sons.Joues.Count == 4 && Sons.Joues[3] == Son.Alerte);
            Sons.Actifs = true;
        }

        private static void EssaiCourbeUnique()
        {
            var g = new GrapheHistorique { Zone = new RectangleF(0, 0, 600, 300) };
            var rouge = Theme.Vif;
            var series = new[] { Enumerable.Repeat((float?)60, 60).ToArray(), Enumerable.Repeat((float?)40, 60).ToArray(), new float?[60], Enumerable.Repeat((float?)35, 60).ToArray() };
            foreach (int choix in new[] { 0, 1, 3 })
            {
                g.Montrer(series, choix, DateTime.UtcNow, 60);
                using (var b = new Bitmap(600, 300, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (Graphics d = Graphics.FromImage(b)) { Peindre.Qualite(d); g.Dessiner(d); }
                    // Sur une colonne entre deux heures, on compte les traits épais : il ne doit y en avoir qu'un.
                    int traits = 0;
                    bool dedans = false;
                    for (int y = 0; y < 264; y++)
                    {
                        Color c = b.GetPixel(333, y);
                        bool trait = c.A > 230 && Math.Abs(c.R - rouge.R) + Math.Abs(c.G - rouge.G) + Math.Abs(c.B - rouge.B) < 40;
                        if (trait && !dedans) traits++;
                        dedans = trait;
                    }

                    Verifier("Une seule courbe à la fois", traits == 1, "choix " + choix + " : " + traits);
                }
            }

            g.Montrer(series, 2, DateTime.UtcNow, 60);
            Verifier("Capteur sans mesure : un mot d'explication", g.Vide);
        }

        /// <summary>Le vrai fil de travail, en temps réel, avec le PC simulé.</summary>
        private static void EssaiMoteur()
        {
            var m = new MaterielSimule(true);
            var r = new Reglages();
            var ecran = new EcranSimule();
            var moteur = new Moteur(() => m, r, false, ecran, x => new ChargeSimulee(m));
            Instantane dernier = null;
            ResultatVerification fin = null;
            moteur.Publie += i => dernier = i;
            moteur.VerificationFinie += v => fin = v;
            moteur.Demarrer();
            Attendre(() => dernier != null && dernier.Pret, 10);
            Verifier("Le moteur démarre", dernier != null && dernier.Pret && dernier.Mesures.All(x => x.Valeur.HasValue));
            Verifier("Prises vides cachées", dernier.Ventilos.Count == 3, dernier.Ventilos.Count.ToString());
            moteur.Verifier();
            Attendre(() => fin != null, 120);
            Verifier("Vérification complète", fin != null && fin.Terminee && fin.Ventilos.Count(v => v.Repond) == 2 && fin.Carte.Length > 0);
            r.Ventilos = fin.Ventilos;
            r.CarteVerifiee = fin.Carte;
            r.Mode = (int)Mode.Equilibre;
            moteur.Appliquer(r);
            Attendre(() => dernier.Ventilos.Count(v => v.Etat == EtatVentilo.Regle) == 2, 8);
            Verifier("Les deux ventilos sont réglés", dernier.Ventilos.Count(v => v.Etat == EtatVentilo.Regle) == 2);
            Verifier("Carte graphique : annoncée réglable, pas touchée", dernier.GraphiqueReglable && m.CommandeGraphique == null);
            r.GraphiqueEnMarche = true;
            r.VitesseGraphique = 40;
            moteur.Appliquer(r);
            Attendre(() => dernier.Ventilos.Any(v => v.Graphique && v.Etat == EtatVentilo.Regle && v.Tours > 900), 12);
            Verifier("Carte graphique : elle tourne et ça se voit", m.CommandeGraphique >= 40 && dernier.Ventilos.Any(v => v.Graphique && v.Etat == EtatVentilo.Regle && v.Pourcent >= 40 && v.Tours > 900));
            moteur.EntrerEnVeille();
            Verifier("Mise en veille : retour au BIOS", ToutAuBios(m) && m.CommandeGraphique == null);
            moteur.SortirDeVeille();
            Attendre(() => m.Commande(0) != null && m.CommandeGraphique != null, 14);
            Verifier("Réveil : Alizé reprend", m.Commande(0) != null && m.CommandeGraphique != null);
            r.Mode = (int)Mode.Bios;
            moteur.Appliquer(r);
            Attendre(() => ToutAuBios(m), 4);
            Verifier("Mode BIOS : la carte mère reprend, la carte graphique garde son réglage", ToutAuBios(m) && m.CommandeGraphique != null);
            r.TypePc = 2;
            moteur.Appliquer(r);
            Attendre(() => m.CommandeGraphique == null, 4);
            Verifier("Portable : jamais touchée", m.CommandeGraphique == null);
            r.TypePc = 1;
            r.Mode = (int)Mode.Equilibre;
            moteur.Appliquer(r);
            Attendre(() => m.Commande(0) != null && m.CommandeGraphique != null, 6);
            string diagnostic = null;
            moteur.DemanderDiagnostic(t => diagnostic = t);
            Attendre(() => diagnostic != null, 5);
            Verifier("Diagnostic complet", diagnostic != null && diagnostic.Contains("ITE IT8689E") && diagnostic.Contains("répond") && diagnostic.Contains("toujours en marche à 40 %"));
            Verifier("Diagnostic sans nom d'utilisateur", diagnostic != null && !diagnostic.Contains(Environment.UserName + " ") && !diagnostic.Contains(Environment.MachineName));
            Console.WriteLine(diagnostic);
            moteur.TesterRefroidissement();
            Attendre(() => dernier.Essai.EnCours, 4);
            Verifier("Le test démarre", dernier.Essai.EnCours);
            moteur.ArreterTest();
            Attendre(() => !dernier.Essai.EnCours && dernier.Essai.Verdict == Verdict.Interrompu, 4);
            Verifier("Le test s'arrête quand on le demande", dernier.Essai.Verdict == Verdict.Interrompu && !m.AFond);

            r.ModeJeu = true;
            r.ModeEnJeu = (int)Mode.Performance;
            moteur.Appliquer(r);
            ecran.Jeu = "Mon jeu";
            m.Joue = true;
            Attendre(() => dernier.EnJeu, 40);
            Verifier("Le jeu est repéré, le mode change", dernier.EnJeu && dernier.ModeEffectif == Mode.Performance && dernier.Mode == Mode.Equilibre && dernier.Raison == Raison.Jeu, dernier.ModeEffectif.ToString());
            ecran.Jeu = null;
            m.Joue = false;

            r.CarteVerifiee = "autre carte";
            r.ModeJeu = false;
            moteur.Appliquer(r);
            Attendre(() => ToutAuBios(m), 4);
            Verifier("Autre carte mère : on ne règle rien", ToutAuBios(m));
            r.CarteVerifiee = fin.Carte;
            moteur.Appliquer(r);
            Attendre(() => m.Commande(0) != null, 4);
            moteur.Arreter();
            Verifier("Fermeture : retour au BIOS", ToutAuBios(m) && m.CommandeGraphique == null);
        }

        private static void Attendre(Func<bool> condition, int secondes)
        {
            DateTime fin = DateTime.UtcNow.AddSeconds(secondes);
            while (!condition() && DateTime.UtcNow < fin) System.Threading.Thread.Sleep(60);
        }
    }
}
