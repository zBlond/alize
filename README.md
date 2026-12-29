# Alizé

Les températures de ton PC et le réglage de tes ventilos, dans une seule appli Windows.

![Accueil d'Alizé](apercu.png)

## Ce que ça fait

- Températures du processeur, de la carte graphique, de la carte mère et des disques, en direct et sur sept jours.
- Réglage des ventilos d'une tour : Silencieux, Équilibré, Performance ou ta propre courbe.
- Ventilos de la carte graphique (NVIDIA, sur une tour) : ils peuvent tourner même au repos, à la vitesse de ton choix.
- Mode Frais sur portable : le processeur chauffe moins, avec un peu de puissance en moins.
- Un mode différent pour chaque jeu, et un bilan après chaque partie.
- Test de refroidissement, comparé au précédent.
- Thème transparent ou classique, français ou anglais.

## Installer

Télécharge [Alize.exe](https://github.com/zBlond/alize/releases/latest/download/Alize.exe) et ouvre-le. Il faut Windows 10 ou 11, en 64 bits.

L'appli n'est pas signée, donc Windows affiche un avertissement : « Informations complémentaires », puis « Exécuter quand même ». À chaque envoi de code, GitHub vérifie qu'il se fabrique sans erreur. L'empreinte SHA-256 du fichier est affichée à côté de chaque version, pour le contrôler.

**Tu joues sur FACEIT ?** N'installe pas Alizé : son anti-triche refuse PawnIO, le pilote qui lit les capteurs.

## Sécurité des ventilos

- Au départ, le BIOS garde la main. Alizé ne règle rien tant que tu n'as pas choisi un mode.
- Jamais sous 30 %. À fond dès que le processeur atteint 90°.
- La carte graphique garde la main sur ses ventilos, sauf si tu demandes le contraire. Elle la reprend si sa température devient illisible ou s'ils n'obéissent pas.
- Si la température du processeur devient illisible, si l'appli se ferme ou si le PC se met en veille, le BIOS reprend la main.

## Internet

Une fois par jour, Alizé demande à GitHub s'il existe une version plus récente. Ça se coupe dans les réglages. Il n'envoie aucune autre donnée.

## Fabriquer l'appli

Double-clique sur `Fabriquer Alize.cmd`. Il télécharge LibreHardwareMonitor et PawnIO, vérifie leur empreinte, puis utilise le compilateur déjà présent dans Windows.

## Logiciels utilisés

LibreHardwareMonitor, PawnIO, la police Onest et d'autres : voir [LICENCES.txt](ressources/LICENCES.txt). Le code d'Alizé est visible pour qu'on puisse le vérifier. Il n'est pas sous licence libre.
