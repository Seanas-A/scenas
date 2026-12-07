# Scenas

**Change d'écrans et de son en un clic.**

Tu as plusieurs écrans, une télé, un casque, des enceintes, et tu passes ton temps dans les réglages
de Windows pour passer du bureau au jeu ou au film ? Scenas retient chaque configuration sous forme
de « scène ». Un clic, un raccourci clavier, et tout se met en place.

![La page des scènes : une carte par configuration](docs/images/scenes.png)

**[⬇ Télécharger Scenas pour Windows](https://github.com/Seanas-A/scenas/releases/latest/download/Scenas-win-Setup.exe)** · gratuit, sous licence [MIT](LICENSE)

## Comment ça marche

```mermaid
flowchart LR
    A["Un clic sur une carte"] --> S(["Une scène"])
    B["Un raccourci clavier"] --> S
    C["L'icône près de l'horloge"] --> S
    S --> E["Les écrans<br/>allumés ou éteints, place,<br/>résolution, fréquence"]
    S --> O["Le son<br/>enceintes, casque, télé…"]
```

Une scène dit quels écrans sont allumés, où ils sont placés, lequel est le principal, et par où
sort le son. Scenas sait à tout moment laquelle est en place.

## Créer une scène

Tu places les écrans à la souris, comme sur ton bureau : celui que tu lâches reste où tu l'as mis,
et les autres lui font de la place. Tu choisis ensuite la résolution, la fréquence, le son, une
couleur, une icône et un raccourci.

![L'éditeur de scène](docs/images/editeur.png)

Le plus rapide reste de régler Windows comme tu l'aimes, puis de cliquer sur « Capturer l'état
actuel ».

## Installer

1. Télécharge l'installeur avec le bouton plus haut et lance-le. Aucun droit administrateur n'est
   demandé.
2. Windows affiche « Windows a protégé votre ordinateur », parce que l'installeur n'est pas signé.
   Clique sur « Informations complémentaires », puis « Exécuter quand même ».
3. Scenas s'ouvre avec une première scène, « Par défaut », qui reproduit tes écrans et ton son tels
   qu'ils sont. Il ne reste qu'à créer les suivantes.

Les mises à jour se proposent toutes seules : un bouton « Installer la version… » apparaît en bas
à gauche de la fenêtre quand il y en a une.

## Bon à savoir

- **Tu ne restes pas sans image.** Quand une scène risque d'éteindre l'écran que tu regardes,
  Scenas demande une confirmation et revient en arrière tout seul si tu ne réponds pas.
- **Projet jeune.** Il n'a été essayé que sur une seule machine : trois écrans, Windows 11. Les
  écrans en portrait ne sont pas gérés.
- **Un souci chez toi ?** Ouvre un [ticket](https://github.com/Seanas-A/scenas/issues). Une
  [capture de diagnostic](docs/technique.md#diagnostic-et-captures-réelles) de ta configuration est
  l'aide la plus utile : elle ne contient ni le nom de ta machine ni celui de ton matériel.
- **Désinstaller** se fait depuis les Paramètres de Windows, comme pour n'importe quelle
  application. Tes scènes restent dans `%APPDATA%\Scenas`.

## Pour les curieux

Scenas est écrit en C#, et son moteur est couvert par des tests automatiques qui tournent sans
matériel. Le fonctionnement interne, la compilation et la publication d'une version sont décrits dans
[docs/technique.md](docs/technique.md).
