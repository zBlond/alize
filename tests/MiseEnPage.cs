using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Alize.Essais
{
    /// <summary>
    /// Place chaque page dans des centaines de largeurs et d'états, et vérifie que rien ne dépasse,
    /// que rien ne se chevauche et qu'aucun texte n'est coupé.
    /// </summary>
    internal static class MiseEnPage
    {
        private static readonly Dictionary<string, int> Deja = new Dictionary<string, int>();

        private static void Dire(string quoi, bool bon, string detail)
        {
            // Un même défaut se répète à toutes les largeurs : on ne le montre qu'une fois.
            if (!bon)
            {
                int n;
                Deja.TryGetValue(quoi, out n);
                Deja[quoi] = n + 1;
                if (n > 0) return;
            }

            Programme.Verifier(quoi, bon, detail);
        }

        public static void Essayer()
        {
            Essayer("fr", false, 1f, 1.25f, 1.5f);
            Essayer("en", false, 1f, 1.5f);
            Essayer("fr", true, 1f);
            Essayer("en", true, 1f);
            foreach (float t in new[] { 0.9f, 1.2f })
            {
                Echelle.Taille = t;
                Essayer(t < 1 ? "fr" : "en", false, 1f);
            }

            Echelle.Taille = 1;
            Langue.Choisir("fr");
            Theme.Portable = false;
            Programme.Verifier("Tous les textes des pages sont traduits", Langue.Manquants.Count == 0, string.Join(" / ", Langue.Manquants.ToArray()));
        }

        private static void Essayer(string langue, bool portable, params float[] ecrans)
        {
            Langue.Choisir(langue);
            Theme.Portable = portable;
            foreach (float ecran in ecrans)
            {
                Echelle.Ecran = ecran;
                foreach (string etat in new[] { "normal", "bios", "plein", "vide", "chaud", "erreur", "pilote", "conflit", "longs noms" })
                {
                    Reglages r = Preparer(etat);
                    r.TypePc = portable ? 2 : 1;
                    Instantane i = Photo(etat, r);
                    i.Portable = portable;
                    if (portable)
                    {
                        // Presque aucun portable ne montre ses ventilos. On garde quelques cas où il les montre.
                        if (etat != "plein" && etat != "longs noms") i.Ventilos.Clear();
                        if (etat != "vide" && etat != "erreur") i.Batterie = new EtatBatterie { Niveau = 100, Capacite = etat == "bios" ? (float?)null : 100, Branchee = etat != "normal", Minutes = 185 };
                    }

                    var maj = new EtatMaj { Sortie = etat == "bios" || etat == "plein" || etat == "pilote" ? new Sortie { Version = "10.10.10" } : null, Avancement = etat == "plein" ? 100 : (int?)null, Erreur = etat == "pilote" ? Langue.T("Le téléchargement n'a pas marché. Vérifie ta connexion et réessaie.") : null };
                    if (portable && i.Pret)
                    {
                        i.FraisVoulu = etat != "normal";
                        i.FraisActif = etat != "normal" && etat != "plein";
                        i.FraisSansEffet = etat == "bios";
                        i.FraisRefuse = etat == "conflit";
                        i.FraisParJeu = etat == "longs noms" || etat == "plein";
                    }
                    else if (etat == "longs noms") i.Raison = Raison.CeJeu;
                    if (etat == "longs noms" || etat == "plein") i.NomJeu = "Le Jeu au Très Long Nom, Édition Spéciale";

                    if (etat != "vide" && etat != "erreur") i.Gourmands = new List<Gourmand> { new Gourmand { Nom = Alize.Programmes.NomLisible(etat == "longs noms" ? "MWMWMWMWMWMWMWMWMWMWMWMWMWM" : etat == "chaud" ? "MsMpEng" : "wallpaper64"), Part = 88 } };
                    foreach (int largeur in new[] { 624, 700, 768, 800, 860, 900, 960, 1000, 1040, 1100, 1240, 1366, 1600, 1904, 2540 })
                    {
                        Echelle.Fenetre = 1;
                        Echelle.Adapter((int)(largeur * ecran), (int)(800 * ecran));
                        var scene = new Scene { Size = new Size((int)(largeur * ecran), (int)(800 * ecran)) };
                        var bandeau = new Bandeau();
                        var onglets = portable ? new Segments(Langue.T("Accueil"), Langue.T("Historique"), Langue.T("Réglages")) : new Segments(Langue.T("Accueil"), Langue.T("Ventilos"), Langue.T("Historique"), Langue.T("Réglages"));
                        var boutons = new[] { Commande.Petite, Commande.Reduire, Commande.Agrandir, Commande.Fermer }.Select(c => new BoutonFenetre(c, null)).ToArray();
                        scene.DisposerFixes = l =>
                        {
                            bandeau.Disposer(l, onglets, boutons);
                            scene.HautPage = Echelle.D(Bandeau.Fin);
                        };
                        scene.Reorganiser();
                        string combien = largeur + " à " + ecran * 100 + " %, " + langue;
                        Dire("Barre du haut : les onglets tiennent", onglets.Zone.Left >= bandeau.Zone.Left && onglets.Zone.Right <= bandeau.Fermeture - 4 && onglets.LargeurIdeale(12) <= onglets.Zone.Width + 2,
                            combien + " onglets " + onglets.Zone + " boutons " + bandeau.Commandes);
                        Dire("Barre du haut : les boutons sont dedans", boutons.All(b => bandeau.Zone.Contains(b.Zone)) && bandeau.Zone.Right <= scene.Width - Echelle.D(24) + 1, combien);
                        foreach (Page p in new Page[] { new PageAccueil { PiloteAbsent = etat == "pilote", Maj = maj }, new PageVentilos(r), new PageHistorique(new Historique(null)), new PageReglages(r, true) })
                        {
                            p.Montrer(i);
                            scene.Montrer(p);
                            p.Montrer(i);
                            scene.Reorganiser();
                            Controler(p, scene, p.GetType().Name + ", " + etat + ", " + langue + (portable ? " portable" : ""), largeur + " à " + ecran * 100 + " %");

                            // Chaque bouton « Infos » : sa fenêtre s'ouvre, dit quelque chose, et tient même dans la plus petite fenêtre
                            foreach (Bouton b in p.Elements.OfType<Bouton>().Where(b => b.Visible && b.Texte == Langue.T("Infos")).ToList())
                            {
                                foreach (int bas in new[] { 460, 800 })
                                {
                                    scene.Height = (int)(bas * ecran);
                                    b.Clic();
                                    Dire("Infos vide : " + b.Nom, scene.DialogueOuvert.Elements.OfType<Libelle>().Count(t => t.Texte.Length > 0) >= 3, etat);
                                    ControlerDialogue(scene.DialogueOuvert, scene, b.Nom + ", " + bas + ", " + langue + (portable ? " portable" : ""), largeur);
                                    scene.FermerDialogue();
                                }
                            }

                            if (!(p is PageVentilos) || portable) continue;

                            // Vitesse fixe : pour tous, puis pour un ventilo, avec ou sans son propre réglage
                            var viser = typeof(PageVentilos).GetMethod("Viser", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                            for (int cas = 0; cas < 4; cas++)
                            {
                                if (cas > 0 && r.Ventilos.Count == 0) break;
                                r.Fixe = cas == 1 ? 0 : 55;
                                if (cas > 0)
                                {
                                    r.Ventilos[0].CourbeAPart = cas < 3;
                                    r.Ventilos[0].Courbe = Courbes.Assainir(null);
                                    r.Ventilos[0].Fixe = cas == 1 ? 100 : 0;
                                }

                                viser.Invoke(p, new object[] { cas > 0 ? 1 : 0 });
                                Controler(p, scene, "PageVentilos, vitesse fixe " + cas + ", " + etat + ", " + langue, largeur + " à " + ecran * 100 + " %");
                            }

                            r.Fixe = 0;
                            foreach (ReglageVentilo v in r.Ventilos) { v.CourbeAPart = false; v.Courbe = null; v.Fixe = 0; }
                        }

                        for (int nj = 0; nj <= 9; nj += 3)
                        {
                            r.Jeux.Clear();
                            if (nj > 0) r.Jeux.Add(new ReglageJeu { Cle = "j0", Nom = "x", Mode = 3, Frais = 0 });
                            var jeux = new DialogueJeux(r, Enumerable.Range(0, nj).Select(k => new JeuVu { Cle = "j" + k, Nom = k == 0 ? "Le Jeu au Très Long Nom, Édition Spéciale" : "Jeu " + k, Vu = k }).ToList(), () => { });
                            scene.Ouvrir(jeux);
                            ControlerDialogue(jeux, scene, "Un mode par jeu, " + nj + ", " + langue + portable, largeur);
                        }

                        var question = new DialogueVerification { Lancer = () => { }, Arreter = () => { } };
                        scene.Ouvrir(question);
                        ControlerDialogue(question, scene, "Vérification, question, " + langue, largeur);
                        question.Finir(new ResultatVerification { Terminee = true, Ventilos = r.Ventilos }, Mode.Performance);
                        ControlerDialogue(question, scene, "Vérification, résultat, " + etat + ", " + langue, largeur);
                        foreach (Verdict v in new[] { Verdict.TresBon, Verdict.Bon, Verdict.Juste, Verdict.TropChaud, Verdict.Interrompu })
                        {
                            var d = new DialogueEssai(portable) { Lancer = () => { }, Arreter = () => { }, Oublier = () => { } };
                            scene.Ouvrir(d);
                            ControlerDialogue(d, scene, "Test, question, " + langue, largeur);
                            d.Finir(new EtatEssai { Verdict = v, Depart = 41, Max = 88, Secondes = 60, Mode = Mode.Performance, Portable = portable, Stable = 85, Avant = new EssaiGarde { Quand = "2026-09-23T10:00:00", Portable = portable, Mode = (int)Mode.Silencieux, Degres = 71 } });
                            ControlerDialogue(d, scene, "Test, " + v + ", " + langue + portable, largeur);
                        }

                        scene.Dispose();
                    }

                    foreach (string version in new[] { null, "0.1", Alize.Programme.Version })
                        foreach (int largeur in new[] { 624, 700, 860, 1000, 1300 })
                        {
                            Echelle.Fenetre = 1;
                            Echelle.Adapter((int)(largeur * ecran), (int)(600 * ecran));
                            var scene = new Scene { Size = new Size((int)(largeur * ecran), (int)(600 * ecran)) };
                            scene.DisposerFixes = l => scene.HautPage = Echelle.D(Bandeau.Fin);
                            var p = new PageBienvenue(version, true, etat == "chaud", portable);
                            scene.Montrer(p);
                            Controler(p, scene, "Bienvenue " + langue + " " + (version ?? "neuve"), largeur + " à " + ecran * 100 + " %");
                            p.EnCours();
                            p.Echec("Alizé est peut-être encore ouvert près de l'horloge. Ferme-le et réessaie.");
                            Controler(p, scene, "Bienvenue, échec, " + langue, largeur + " à " + ecran * 100 + " %");
                            scene.Dispose();
                        }
                }
            }

            Echelle.Ecran = Echelle.Fenetre = 1;
            Police.Vider();
            Relief.Vider();
        }

        private static Reglages Preparer(string etat)
        {
            var r = new Reglages { Mode = etat == "bios" || etat == "vide" ? 0 : 2, CarteVerifiee = "x" };
            int n = etat == "vide" ? 0 : etat == "plein" ? 7 : 2;
            for (int k = 0; k < n; k++)
                r.Ventilos.Add(new ReglageVentilo
                {
                    Id = "c" + k, IdTours = "f" + k, Repond = k != 5, ToursMax = 1800,
                    Nom = etat == "longs noms" ? "Ventilo du boîtier derrière " + k : k == 0 ? "Ventirad du processeur" : "Ventilo boîtier " + k
                });
            return r;
        }

        private static Instantane Photo(string etat, Reglages r)
        {
            var i = new Instantane { Pret = true, Mode = (Mode)r.Mode, ModeEffectif = (Mode)r.Mode, Verifie = r.Ventilos.Count > 0, NombreReglables = r.Ventilos.Count };
            if (etat == "erreur") return new Instantane { Erreur = "Impossible de lire les capteurs de ce PC." };
            i.Infos = new InfosPc { Processeur = "Intel Core i7-14700KF", CarteGraphique = etat == "longs noms" ? "NVIDIA GeForce RTX 4070 Ti SUPER Laptop GPU" : "NVIDIA GeForce RTX 5060 Ti" };
            float cpu = etat == "chaud" ? 96 : 58;
            i.Mesures = new[]
            {
                new Mesure { Famille = Famille.Processeur, Valeur = cpu, Historique = Enumerable.Range(0, 120).Select(k => cpu - k % 9).ToArray() },
                new Mesure { Famille = Famille.CarteGraphique, Valeur = 71, Historique = Enumerable.Range(0, 120).Select(k => 60f + k % 11).ToArray() },
                new Mesure { Famille = Famille.CarteMere, Valeur = 38 }, new Mesure { Famille = Famille.Stockage, Valeur = 44 }
            };
            i.Details = etat == "vide" ? new DetailsPc() : new DetailsPc { ChargeCpu = 100, WattsCpu = 253, ChargeGpu = 100, WattsGpu = 320, MemoireGpu = 11.8f, MemoireGpuTotale = 12 };
            i.Ventilos = r.Ventilos.Select((v, k) => new VueVentilo { Id = v.Id, Nom = v.Nom, Tours = k == 1 && etat == "chaud" ? 0 : 1790, Pourcent = 99, Etat = k == 1 && etat == "chaud" ? EtatVentilo.Arrete : v.Repond ? EtatVentilo.Regle : EtatVentilo.NeRepondPas }).ToList();
            if (etat != "vide")
            {
                i.GraphiqueReglable = true;
                i.GraphiqueRefuse = etat == "chaud";
                r.GraphiqueEnMarche = etat == "chaud" || etat == "plein";
                i.Ventilos.Add(new VueVentilo { Id = "graphique", Nom = Langue.T("Carte graphique"), Tours = etat == "plein" ? 1240 : 0, Pourcent = r.GraphiqueEnMarche ? 40 : (float?)null, Etat = r.GraphiqueEnMarche ? EtatVentilo.Regle : EtatVentilo.Carte, Graphique = true });
            }

            if (etat == "plein") i.Disques = Enumerable.Range(0, 5).Select(k => new Disque { Nom = "Samsung SSD 990 PRO with Heatsink 4TB", Temperature = 55, Vie = 100 }).ToList();
            else if (etat != "vide") i.Disques.Add(new Disque { Nom = "SSD NVMe 1 To", Temperature = 44, Vie = 97 });
            i.CapteursCarteMere = Enumerable.Range(1, 6).Select(k => new CapteurTemp { Id = "t" + k, Nom = "Temperature #" + k, Valeur = 30 + k }).ToList();
            i.CapteurCarteMere = "t1";
            if (etat == "conflit") i.Conflit = "EasyTune de Gigabyte";
            if (etat == "chaud") i.Avertissement = "« Ventilo boîtier 1 » ne tourne plus. Vérifie qu'il est branché et que rien ne le bloque.";
            i.DernierePartie = etat == "vide" || etat == "bios" ? null : new Bilan { Nom = "Un jeu au nom vraiment très très long, édition", Minutes = 125, CpuMax = 84, GpuMax = 79, MinutesChaudes = 34 };
            i.Poussiere = etat == "chaud" ? new EtatPoussiere { Avis = Poussiere.ANettoyer, Ecart = 6, JoursManquants = 0 } : etat == "conflit" ? new EtatPoussiere { TropVariable = true, JoursManquants = 0 } : new EtatPoussiere { JoursManquants = 4 };
            return i;
        }

        private static string Nommer(Element e)
        {
            return e.GetType().Name + " « " + (e.Nom.Length > 40 ? e.Nom.Substring(0, 40) : e.Nom) + " »";
        }

        private static void Controler(Page p, Scene s, string ou, string taille)
        {
            float bord = Echelle.D(8);
            List<Carte> cartes = p.Cartes.Where(c => c.Visible).ToList();
            foreach (Carte c in cartes)
            {
                Dire(ou + " : une carte dépasse", c.Zone.Left >= Echelle.D(24) - 1 && c.Zone.Right <= s.Width - Echelle.D(24) + 1 && c.Zone.Bottom <= p.Hauteur + 1, taille + " " + c.Zone);
                foreach (Carte d in cartes)
                    if (c != d) Dire(ou + " : deux cartes se touchent", !RectangleF.Inflate(c.Zone, Echelle.D(5), Echelle.D(5)).IntersectsWith(d.Zone), taille + " " + c.Zone + " " + d.Zone);
            }

            // Deux cartes voisines sont au même niveau, ou franchement décalées. Jamais décalées de quelques points.
            foreach (Carte c in cartes)
                foreach (Carte d in cartes)
                {
                    if (c == d) continue;
                    float haut = Math.Abs(c.Zone.Top - d.Zone.Top), bas = Math.Abs(c.Zone.Bottom - d.Zone.Bottom), ecart = d.Zone.Top - c.Zone.Bottom, cote = d.Zone.Left - c.Zone.Right;
                    Dire(ou + " : cartes mal alignées", (haut < 0.6f || haut > Echelle.D(24)) && (bas < 0.6f || bas > Echelle.D(24)), taille + " " + c.Zone + " " + d.Zone);
                    bool dessous = c.Zone.Left < d.Zone.Right && d.Zone.Left < c.Zone.Right, aCote = c.Zone.Top < d.Zone.Bottom && d.Zone.Top < c.Zone.Bottom;
                    if (dessous && ecart > 0 && ecart < Echelle.D(24)) Dire(ou + " : écart irrégulier en hauteur", Math.Abs(ecart - Echelle.D(12)) < 0.6f, taille + " " + ecart);
                    if (aCote && cote > 0 && cote < Echelle.D(24)) Dire(ou + " : écart irrégulier en largeur", Math.Abs(cote - Echelle.D(12)) < 1.1f, taille + " " + cote);
                }

            List<Element> elements = p.Elements.Where(e => e.Visible).ToList();

            // Le ventilateur se voit en entier : il tient dans sa carte et rien ne passe dessus.
            foreach (Carte c in cartes.Where(k => k.Principale))
            {
                Dire(ou + " : ventilateur trop petit", c.Image.Height >= Echelle.D(110), taille + " " + c.Image);
                Dire(ou + " : le ventilateur dépasse de sa carte", RectangleF.Inflate(c.Zone, -Echelle.D(6), -Echelle.D(6)).Contains(c.Image), taille + " " + c.Image + " " + c.Zone);
                foreach (Element e in elements)
                {
                    if (e is Libelle && ((Libelle)e).Texte.Length == 0) continue;
                    RectangleF i = RectangleF.Intersect(Occupe(e), c.Image);
                    Dire(ou + " : le ventilateur est caché par " + Nommer(e), i.Width <= 2 || i.Height <= 2, taille + " " + Occupe(e) + " " + c.Image);
                }
            }

            foreach (Element e in elements)
            {
                if (e is Libelle && ((Libelle)e).Texte.Length == 0) continue;
                Carte c = cartes.FirstOrDefault(k => k.Zone.Contains(e.Zone.X + 2, e.Zone.Y + 2));
                Dire(ou + " : hors de toute carte, " + Nommer(e), c != null, taille + " " + e.Zone);
                if (c == null) continue;
                RectangleF z = Occupe(e);
                Dire(ou + " : dépasse de sa carte, " + Nommer(e), z.Left >= c.Zone.Left + bord && z.Right <= c.Zone.Right - bord && z.Top >= c.Zone.Top + 2 && z.Bottom <= c.Zone.Bottom - bord,
                    taille + " élément " + z + " carte " + c.Zone);
                Textes(e, ou, taille);
            }

            Chevauchements(elements, ou, taille);
        }

        /// <summary>Place vraiment prise : un texte aligné à droite dans une grande zone n'en occupe qu'un bout.</summary>
        private static RectangleF Occupe(Element e)
        {
            var l = e as Libelle;
            if (l == null) return e.Zone;
            float w = l.Lignes ? l.Zone.Width : Math.Min(l.Zone.Width, l.Largeur);
            float h = l.Lignes ? l.HauteurPour(l.Zone.Width) : Math.Min(l.Zone.Height, l.Taille * 1.3f * Echelle.Facteur);
            float x = l.Horizontal == StringAlignment.Far ? l.Zone.Right - w : l.Zone.X, y = l.Lignes ? l.Zone.Y : l.Zone.Y + (l.Zone.Height - h) / 2;
            return new RectangleF(x, y, w, h);
        }

        private static void Textes(Element e, string ou, string taille)
        {
            var l = e as Libelle;
            if (l != null)
            {
                bool peutCouper = l.Nom.Contains("Laptop GPU") || l.Nom.Contains("vraiment très") || l.Nom.Contains("MWMW"); // noms venus d'ailleurs, trop longs : des points de suspension
                if (l.Lignes) Dire(ou + " : texte coupé en bas, " + Nommer(e), l.HauteurPour(l.Zone.Width) <= l.Zone.Height + 3, taille + " " + l.HauteurPour(l.Zone.Width) + " pour " + l.Zone.Height);
                else Dire(ou + " : texte coupé, " + Nommer(e), peutCouper || l.Largeur <= l.Zone.Width + 3, taille + " " + l.Largeur + " pour " + l.Zone.Width);
            }

            var b = e as Bouton;
            if (b != null) Dire(ou + " : bouton trop étroit, " + Nommer(e), b.Gauche && b.Texte.StartsWith("Ventilo du boîtier derrière") || b.Largeur <= b.Zone.Width + Echelle.D(12), taille + " " + b.Largeur + " pour " + b.Zone.Width);
            var s = e as Segments;
            if (s != null) Dire(ou + " : choix trop serré, " + Nommer(e), s.LargeurIdeale(8) <= s.Zone.Width + 2, taille + " " + s.LargeurIdeale(8) + " pour " + s.Zone.Width);
        }

        private static void Chevauchements(List<Element> elements, string ou, string taille)
        {
            for (int a = 0; a < elements.Count; a++)
                for (int b = a + 1; b < elements.Count; b++)
                {
                    if (elements[a] is LigneChoix && elements[b] is ListeTemperatures && RectangleF.Inflate(elements[b].Zone, 1, 1).Contains(elements[a].Zone)) continue; // posée exprès sur sa ligne
                    RectangleF i = RectangleF.Intersect(Occupe(elements[a]), Occupe(elements[b]));
                    if (elements[a].Nom.Length == 0 && elements[a] is Libelle || elements[b].Nom.Length == 0 && elements[b] is Libelle) continue;
                    Dire(ou + " : se chevauchent, " + Nommer(elements[a]) + " et " + Nommer(elements[b]), i.Width <= 2 || i.Height <= 2, taille + " " + Occupe(elements[a]) + " " + Occupe(elements[b]));
                }
        }

        private static void ControlerDialogue(Dialogue d, Scene s, string ou, int largeur)
        {
            string taille = largeur + " px";
            Dire(ou + " : la fenêtre tient à l'écran", d.Cadre.Left >= 0 && d.Cadre.Right <= s.Width && d.Cadre.Bottom <= s.Height, taille + " " + d.Cadre);
            var cadre = new RectangleF(0, 0, d.Cadre.Width, d.Cadre.Height);
            List<Element> elements = d.Elements.Where(e => e.Visible).ToList();
            foreach (Element e in elements)
            {
                Dire(ou + " : dépasse, " + Nommer(e), cadre.Contains(Occupe(e)), taille + " " + e.Zone + " " + cadre);
                Textes(e, ou, taille);
            }

            Chevauchements(elements, ou, taille);
        }
    }
}
